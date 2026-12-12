using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows.Forms;
using ArisenStudio.Forms.Dashboard;
using ArisenStudio.Forms.Dialogs;
using ArisenStudio.Io;
using ArisenStudio.Localization;
using ArisenStudio.Models.Database;
using ArisenStudio.Models.Release_Data;
using ArisenStudio.Models.Resources;
using ArisenStudio.Runtime.Startup;
using ArisenStudio.Services;
using ArisenStudio.Services.Adapters;
using ArisenStudio.Shell;
using ArisenStudio.Shell.Wiring;
using FluentFTP;
using Newtonsoft.Json;

namespace ArisenStudio.Runtime
{
    /// <summary>
    /// One call that wires the whole application: <see cref="AppBootstrapper.Initialize" /> (log and settings), the
    /// adapters of Services/Adapters, a <see cref="ShellServices" /> and <see cref="DialogContext" /> built from them,
    /// and <see cref="ShellController.Attach" />.
    /// <code>
    /// using (ShellForm shell = new ShellForm())
    /// {
    ///     FullShellIntegration.Attach(shell, smoke);   // instead of AppBootstrapper.AttachToShell(shell, smoke)
    ///     Application.Run(shell);
    /// }
    /// </code>
    /// Why this does not call <see cref="AppBootstrapper.AttachToShell" />: that method builds its own ShellServices (no
    /// adapters, no dialog context) and has no parameter to replace it, and ShellController.Attach may run only once per
    /// shell. So this class calls <see cref="AppBootstrapper.Initialize" /> (public, idempotent) and repeats the small
    /// remainder of AttachToShell (save settings on close, smoke rethrow, attach-failure status). Use this OR
    /// AttachToShell, never both. <see cref="AppBootstrapper.Controller" /> stays null; use <see cref="Controller" /> here.
    /// <para>
    /// Smoke mode is offline by construction. Nothing here connects, downloads or starts a task. The catalog and the
    /// feeds are empty (no database load, no release check, no news), the FTP client provider answers null (so FTP work
    /// fails with "There is no FTP connection to the console."), and the screenshot uploader has no endpoint. In smoke
    /// mode nothing is read from or written to the real user folder (backup records stay in memory).
    /// FullShellIntegration creates no HttpClient in smoke. Static HttpClient fields elsewhere are lazy and may exist
    /// without sending a request. The download transfers and the cheats fetch make no request in smoke (see
    /// BuildDialogContext), and none of the network or process-wide startup behaviours below run.
    /// </para>
    /// <para>
    /// Normal mode also runs the startup behaviours (<c>Runtime/Startup</c>), each with its own catch-all that logs
    /// through <see cref="AppBootstrapper.LogError" />: the single-instance guard (first, in <see cref="Attach" />),
    /// then, once the shell is shown, the server status check with the maintenance gate and the What's New dialog (one
    /// network request, plus a release-list fetch while the What's New flag is set), the idle timer, and the
    /// current-game poll (inert until a console connection exists). The idle timer runs in normal mode only (Q-085).
    /// </para>
    /// UI thread only. Nothing was compiled or run.
    /// </summary>
    internal static class FullShellIntegration
    {
        private static ShellController _controller;
        private static AdapterContext _adapterContext;
        private static DialogContext _dialogContext;
        private static ShellServices _services;
        private static BackupFilesData _backupFiles;
        private static string _backupFilesPath;

        // Startup behaviours. All touched on the UI thread only (Attach, FormClosed), except where a handler says otherwise.
        private static SingleInstanceGuard _guard;
        private static ShellForm _startupShell;
        private static IdleStatusTimer _idle;
        private static EventHandler<StatusEventArgs> _idleStatusHandler;
        private static CurrentGamePoller _poller;
        private static IConsoleConnection _pollConnection;
        private static EventHandler _pollConnectionChanged;

        // PS3 adapters (webMAN). Set by WirePs3Adapters on the UI thread; cleared by StopPs3Wiring.
        private static string _ps3Address;
        private static IConsoleConnection _ps3Connection;
        private static EventHandler _ps3ConnectionChanged;

        // PS3 FTP session and webMAN connection (normal mode only; both null in smoke mode). Set in Attach BEFORE
        // BuildAdapterContext and BuildDialogContext run. Those two keep their signatures (owner decision D-156: the b108
        // self-checks call BuildDialogContext by name with 2 arguments), so the connection values reach them through these
        // fields instead of parameters. Read on the UI thread, and by the delegates the builders create. Cleared by CleanUpStartup.
        private static Ps3FtpSession _ftpSession;
        private static IConsoleConnection _consoleConnection;

        // Old behaviour (MainWindow.cs:215): the maintenance message is followed by Application.Exit(). Q-010.
        private const bool ExitOnMaintenance = true;

        // Result of the single internet check (normal mode only). Set in Attach, before the shell's Shown event, and read by the Shown startup handler.
        private static bool _internetConnected;

        // Smoke flag of the current Attach. The PS3 wiring reads it (Q-081: AllowNetwork = !_smoke).
        private static bool _smoke;

        // Test seam: what shows the "no internet" box. Production uses the non-blocking helper (see below). A self-check swaps in a recorder
        // that answers OK, so the check does not open a modal box. Smoke never reaches the handler that uses it (the Shown
        // subscription stays under !smokeMode), so smoke behaviour is unchanged.
        // Cross-area (granted, GRANT 5): the default is the non-blocking helper path (ToolFormSupport.ShowWarning honours
        // NonBlockingErrors), not a raw MessageBox. The signature is kept for the self-check seam.
        internal static Func<IWin32Window, string, string, MessageBoxButtons, MessageBoxIcon, DialogResult> ShowNotice = ShowOfflineBox;

        private static DialogResult ShowOfflineBox(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            ArisenStudio.Forms.Tools.ToolFormSupport.ShowWarning(owner, caption, text);
            return DialogResult.OK;
        }

        /// <summary>
        /// D-62 (GRANT 5): the one concise offline notice of this start, through ShowNotice (non-blocking helper by default).
        /// Only the no-internet start and the Unreachable status reach it, and those two paths are mutually exclusive, so
        /// a start shows at most one notice. Smoke never reaches it.
        /// </summary>
        private static void ShowOfflineNoticeOnce(ShellForm shell)
        {
            string text = ResourceText.Get("NO_INTERNET_CONNECTION", "You must be connected to the Internet to use this application.");
            string caption = ResourceText.Get("NO_INTERNET_CONNECTION_TITLE", "No Internet Detected");
            ShowNotice(shell, text, caption, MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
            AppHost.SetStatus(caption);
        }

        /// <summary>True when <see cref="Attach" /> found another running instance (normal mode only). The shell then closes itself once shown.</summary>
        public static bool AnotherInstanceRunning { get; private set; }

        /// <summary>The controller created by <see cref="Attach" />, or null.</summary>
        public static ShellController Controller
        {
            get { return _controller; }
        }

        /// <summary>The adapter context shared by the adapters. Null before <see cref="Attach" />. The host fills its Catalog after a database load.</summary>
        public static AdapterContext Adapters
        {
            get { return _adapterContext; }
        }

        /// <summary>The services given to the controller. Null before <see cref="Attach" />.</summary>
        public static ShellServices Services
        {
            get { return _services; }
        }

        /// <summary>The dialog context given to the controller. Null before <see cref="Attach" />.</summary>
        public static DialogContext Dialogs
        {
            get { return _dialogContext; }
        }

        /// <summary>
        /// Wires the application to the shell. Call once, on the UI thread, after <c>new ShellForm()</c> and before
        /// <c>Application.Run</c>. Normal mode: an attach failure is logged and shown in the status strip, and null is
        /// returned. Smoke mode: the failure is rethrown.
        /// </summary>
        /// <returns>The controller, or null when it could not be attached.</returns>
        public static ShellController Attach(ShellForm shell, bool smokeMode)
        {
            if (shell == null)
            {
                throw new ArgumentNullException("shell");
            }
            if (_controller != null && _controller.IsAttached)
            {
                throw new InvalidOperationException("FullShellIntegration is already attached to a shell.");
            }

            // Startup 1: single-instance guard, taken before anything else (Q-035): before AppBootstrapper.Initialize (log and
            // settings), so a second instance never mutates the live instance's log or settings. Normal mode only: smoke runs may
            // be started in parallel and must not touch a process-wide object. A failure of the guard itself counts as "not a
            // duplicate", so the app still launches; it is logged once the logger exists.
            _smoke = smokeMode;
            SingleInstanceGuard guard = null;
            bool duplicate = false;
            Exception guardError = null;
            if (!smokeMode)
            {
                try
                {
                    guard = new SingleInstanceGuard();
                    if (!guard.TryAcquire())
                    {
                        duplicate = true;
                        guard.Dispose();
                        guard = null;
                    }
                }
                catch (Exception ex)
                {
                    guardError = ex;
                    guard = null;
                }
            }

            if (duplicate)
            {
                // Q-035 / D-60: stderr line; the interactive box only when not non-blocking; Program exits with code 0.
                // The lock file is not unlinked (the guard only releases the flock). Nothing is initialised or written here.
                AnotherInstanceRunning = true;
                try
                {
                    Console.Error.WriteLine("ModDeck is already running.");
                }
                catch (Exception)
                {
                }

                if (!ArisenStudio.Forms.Tools.ToolFormSupport.NonBlockingErrors)
                {
                    try
                    {
                        // Cross-area (granted, GRANT 5): routed through ToolFormSupport (same box; non-blocking mode writes a TOOL-NOTICE line).
                        ArisenStudio.Forms.Tools.ToolFormSupport.ShowInfo(null, "ModDeck", "ModDeck is already running.");
                    }
                    catch (Exception)
                    {
                    }
                }

                return null;
            }

            // Log, AppHost.Logger and AppHost.Settings (real user folder, or a temp folder in smoke mode).
            AppBootstrapper.Initialize(smokeMode);

            if (guardError != null)
            {
                AppBootstrapper.LogError(guardError, "The single-instance guard failed; starting without it.");
            }

            // The guard (null in smoke mode or when it failed) is held until the shell closes or is disposed, on this (the acquiring)
            // thread, and released even when the controller fails to attach. The same cleanup stops the idle timer and the poll.
            _guard = guard;
            _startupShell = shell;
            shell.FormClosed += OnShellClosedCleanup;
            shell.Disposed += OnShellDisposedCleanup;

            string settingsPath = AppBootstrapper.SettingsPath;

            // Saves the settings on close even when the controller never attached (same as AppBootstrapper.AttachToShell).
            FormClosingEventHandler saveOnClose = null;
            FormClosedEventHandler unhook = null;
            saveOnClose = delegate (object sender, FormClosingEventArgs e)
            {
                if (!e.Cancel)
                {
                    AppHost.SaveSettings(settingsPath);
                }
            };
            unhook = delegate (object sender, FormClosedEventArgs e)
            {
                shell.FormClosing -= saveOnClose;
                shell.FormClosed -= unhook;
            };
            shell.FormClosing += saveOnClose;
            shell.FormClosed += unhook;

            ShellController controller = new ShellController();
            controller.BrowserLaunchAllowed = !smokeMode;
            controller.RestartAllowed = !smokeMode;
            controller.CacheClearAllowed = !smokeMode;
            try
            {
                _backupFilesPath = smokeMode ? null : UserFolders.BackupFilesData;
                _backupFiles = LoadBackupFiles(_backupFilesPath);

                // PS3 FTP session and webMAN connection (normal mode only). Constructing them does no I/O. A socket opens only
                // inside WebManConsoleConnection.ConnectAsync, which runs on a user connect, never at startup or in smoke mode.
                Ps3FtpSession ftpSession = smokeMode ? null : new Ps3FtpSession();
                IConsoleConnection connection = smokeMode ? null : new WebManConsoleConnection(null, ftpSession);
                _ftpSession = ftpSession;
                _consoleConnection = connection;

                AdapterContext adapters = BuildAdapterContext(settingsPath);
                DialogContext dialogs = BuildDialogContext(adapters, smokeMode);
                DashboardFeeds feeds = BuildDashboardFeeds(smokeMode);

                ShellServices services = new ShellServices
                {
                    // Pages. Each adapter reads the catalog and the settings through the shared context.
                    Dashboard = new DashboardDataSource(adapters, feeds),
                    Downloads = new DownloadsDataSource(adapters),
                    InstalledFiles = new InstalledFilesDataSource(adapters),
                    Library = new LibraryDataSource(adapters),

                    // Connection: the webMAN connection in normal mode; null (NullConsoleConnection) in smoke mode.
                    Connection = connection,
                    // Lookup: the find-by-id paths (library and installed-row details, favourite tiles, installed uninstall). Reads
                    // the same AdapterContext as the data sources, so it sees each catalogue load (no I/O here). Null in smoke mode
                    // does not occur: adapters exist in both modes and the lookup does no network.
                    Lookup = new ShellLookupAdapter(adapters),
                    Dialogs = dialogs,

                    SettingsPath = settingsPath,
                    LoadSettingsOnAttach = false, // AppBootstrapper.Initialize already loaded AppHost.Settings.
                    Localizer = AliasedText.Localizer,   // short keys (CATEGORY, DASHBOARD, ...) resolve through their .resx target
                    DiscordAvailable = false,
                    RunSetupWizardOnFirstUse = !smokeMode,
                    ManageWindowState = !smokeMode,
                    // StartupAsync stays null: the database load and the release check are network work and are not wired here.
                    // The Settings page language change installs the dictionary (LanguageStartup.Switch).
                    SwitchLanguage = SwitchSavedLanguage
                };

                // Normal mode only: the release list (change log) and the online database load. ShellController awaits
                // StartupAsync after the shell is shown, then reloads the dashboard and the visible page. Smoke mode leaves
                // StartupAsync null: no load, no network.
                if (!smokeMode)
                {
                    services.StartupAsync = delegate { return LoadStartupDataAsync(adapters, dialogs, feeds); };
                }
                else if (Environment.GetEnvironmentVariable("ARISEN_CAPTURE_LIVE") == "1")
                {
                    // CI page captures only (ARISEN_CAPTURE_LIVE=1): load the real catalogue over the network, synchronously, before the
                    // shell is shown, so the screenshots show real mods and favourites. Never set in normal use; failures only print.
                    try
                    {
                        // On the thread pool, so no captured UI context can deadlock the blocking wait. A 60 second cap, then continue empty.
                        System.Threading.Tasks.Task live = System.Threading.Tasks.Task.Run(() => LoadDatabaseAsync(adapters, dialogs, feeds, true));
                        if (!live.Wait(TimeSpan.FromSeconds(60)))
                        {
                            Console.WriteLine("CAPTURE-LIVE-FAIL timed out after 60 seconds");
                        }
                        else
                        {
                            live.GetAwaiter().GetResult();
                        }
                        Console.WriteLine("CAPTURE-LIVE-OK catalogue loaded");
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine("CAPTURE-LIVE-FAIL " + ex.GetType().Name + ": " + ex.Message);
                    }
                }

                // Old rule (MainWindow.cs:203, 227): the database load runs only when the internet check passes.
                // The check runs once here, before ShellController's Shown handler reads InternetCheckPassed. Smoke mode: no check.
                _internetConnected = false;
                if (!smokeMode)
                {
                    RunStep("internet check", delegate { _internetConnected = ArisenStudio.Extensions.HttpExtensions.CheckInternetConnection(); });
                }
                controller.InternetCheckPassed = _internetConnected;

                // Saved UI language. Old MainWindow.cs:387-392 applied it on the online branch only, after the database load,
                // and the offline box ran before that in English (DEV-q090-b107). So it is installed here, after the internet
                // check and before the controller attaches (its pages, the first-run wizard and the nav captions read it).
                // The offline box runs later from OnShellShownStartup with no dictionary, so it keeps the English text.
                // Smoke mode never applies it.
                if (LanguageStartup.ShouldApply(smokeMode, _internetConnected))
                {
                    RunStep("saved language", delegate
                    {
                        LanguageStartup.Apply(AppHost.Settings == null ? null : AppHost.Settings.Language, LogLanguageProblem);
                    });
                }

                controller.Attach(shell, services);

                _adapterContext = adapters;
                _dialogContext = dialogs;
                _services = services;
                _controller = controller;

                // Startup 2 to 5. Never throws: every step catches and logs its own failure. Skipped when the attach above fails.
                StartStartupBehaviours(shell, smokeMode, controller);
                return controller;
            }
            catch (Exception ex)
            {
                AppBootstrapper.LogError(ex, "Unable to attach the full shell integration.");
                if (smokeMode)
                {
                    throw;
                }

                try
                {
                    AppHost.SetStatus("Unable to bind the pages: " + ex.Message, ex);
                    shell.SetStatusText("Unable to bind the pages: " + ex.Message);
                }
                catch (Exception)
                {
                }
                return null;
            }
        }

        // ====================================================================================================
        // Startup behaviours (Runtime/Startup). Step 1, the single-instance guard, is in Attach.
        // ====================================================================================================

        private const string MaintenanceMessageEnglish =
            "It looks like our servers are currently undergoing maintenance. Please try again in a little while.\n\n"
            + "If this issue persists after 30 minutes, please contact our support team to report the problem. Thank you for your patience and understanding!";

        private static void StartStartupBehaviours(ShellForm shell, bool smokeMode, ShellController controller)
        {
            // Startup 2 and 3: server status check, maintenance gate, What's New. Network work, so normal mode only.
            // Runs from the shell's Shown event (async), so the UI is never blocked by the request (up to 15 s).
            RunStep("status check and What's New hook", delegate
            {
                if (!smokeMode)
                {
                    shell.Shown += OnShellShownStartup;
                }
            });

            // Startup 4: idle timer. Normal mode only (Q-085): off under --smoke so automated captures are deterministic.
            RunStep("idle timer", delegate
            {
                if (!smokeMode)
                {
                    StartIdleTimer(shell);
                }
            });

            // Startup 5: current-game poll. Normal mode only.
            RunStep("current-game poll", delegate
            {
                if (!smokeMode)
                {
                    StartCurrentGamePoll(shell, controller);
                }
            });

            // Startup 6: PS3 console control and game browser (webMAN). Normal mode only; see WirePs3Adapters.
            RunStep("PS3 console control and browser", delegate
            {
                if (!smokeMode)
                {
                    WirePs3Adapters(controller, _dialogContext);
                }
            });
        }

        // Settings page language change (ShellServices.SwitchLanguage). Installs the dictionary; false keeps the previous one.
        private static bool SwitchSavedLanguage(string name)
        {
            return LanguageStartup.Switch(name, LogLanguageProblem);
        }

        // Writes a language problem to the log file. Never throws (AppBootstrapper.LogError catches its own failures).
        private static void LogLanguageProblem(string message)
        {
            AppBootstrapper.LogError(null, message);
        }

        private static void RunStep(string name, Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                AppBootstrapper.LogError(ex, "Startup step failed (" + name + ").");
            }
        }

        // Runs on the UI thread after the controller's own Shown handler (so the first-run wizard comes first).
        private static async void OnShellShownStartup(object sender, EventArgs e)
        {
            ShellForm shell = sender as ShellForm;
            if (shell == null)
            {
                return;
            }

            try
            {
                shell.Shown -= OnShellShownStartup;

                if (shell.IsDisposed)
                {
                    CompleteRemoteRefresh(false);
                    return;
                }

                // Old rule (MainWindow.cs:232-234) with D-62: no internet shows ONE notice and sets the status; the app stays open.
                // The status check, What's New and the online load are online-only and are skipped.
                if (!_internetConnected)
                {
                    RunStep("no internet message", delegate { ShowOfflineNoticeOnce(shell); });
                    CompleteRemoteRefresh(false);
                    return;
                }

                // Startup 2: status check and maintenance gate.
                bool exit = false;
                try
                {
                    ServerStatus status = await StartupStatusCheck.GetStatusAsync(
                        null,
                        System.Threading.CancellationToken.None,
                        delegate (string message) { AppBootstrapper.LogError(null, message); });

                    // dbclient seam (D-63): the gated database load may use the network only when the server is Up.
                    CompleteRemoteRefresh(status == ServerStatus.Up);

                    if (shell.IsDisposed)
                    {
                        return;
                    }

                    // D-62 (GRANT 5): an Unreachable status is an offline start. ONE notice, no What's New, no update notice;
                    // the app stays open. Smoke never reaches this handler.
                    if (OfflineNoticeRules.ShouldShowOnStart(_smoke, _internetConnected, status))
                    {
                        ShowOfflineNoticeOnce(shell);
                        return;
                    }

                    // D-63: only an explicit maintenance signal exits. Unreachable (network failure or timeout) is offline (D-62).
                    MaintenanceDecision decision = MaintenanceGate.Decide(true, status != ServerStatus.Maintenance);
                    if (decision.ShowMaintenanceMessage)
                    {
                        string text = ResourceText.Get("LABEL_SERVER_MAINTENANCE_MESSAGE", MaintenanceMessageEnglish);
                        string caption = ResourceText.Get("LABEL_SERVER_MAINTENANCE", "Server Maintenance");
                        AppHost.SetStatus(text);
                        MessageBox.Show(shell, text, caption, MessageBoxButtons.OK, MessageBoxIcon.Information);
                        exit = decision.RequestExit && ExitOnMaintenance;
                    }
                }
                catch (Exception ex)
                {
                    CompleteRemoteRefresh(false);
                    AppBootstrapper.LogError(ex, "The server status check failed.");
                }

                if (exit)
                {
                    RunStep("close after maintenance message", delegate
                    {
                        if (!shell.IsDisposed)
                        {
                            shell.Close();
                        }
                    });
                    return;
                }

                if (shell.IsDisposed)
                {
                    return;
                }

                // Startup 3: What's New, once (see ShowWhatsNewAsync).
                try
                {
                    await ShowWhatsNewAsync(shell);
                }
                catch (Exception ex)
                {
                    AppBootstrapper.LogError(ex, "The What's New dialog failed.");
                }

                // Startup 3b: update notice (old CheckApplicationVersion, MainWindow.cs:224). Normal mode only: this handler is
                // hooked only when not in smoke mode, and the early returns above stop it when there is no internet.
                // The What's New dialog can stay open while the shell closes, so check again before raising the notice.
                try
                {
                    if (!shell.IsDisposed)
                    {
                        await CheckForUpdateNoticeAsync();
                    }
                }
                catch (Exception ex)
                {
                    AppBootstrapper.LogError(ex, "The update check failed.");
                }
            }
            catch (Exception ex)
            {
                CompleteRemoteRefresh(false);
                AppBootstrapper.LogError(ex, "The startup status step failed.");
            }
        }

        // Notify only (D-47). Downloads the feed with the default certificate rules (see UpdateNotifier). A newer version sets
        // the existing flag and raises AppHost.UpdateAvailable, which shows the ribbon button. Nothing is downloaded or started.
        // Errors go to the log only (D-48); there is no dialog (D-49).
        private static async Task CheckForUpdateNoticeAsync()
        {
            UpdateCheckOutcome outcome = await UpdateNotifier.CheckAsync(
                ArisenStudio.Extensions.UpdateExtensions.CurrentVersion.ToString(),
                System.Threading.CancellationToken.None);

            if (outcome.Error != null)
            {
                AppBootstrapper.LogError(null, outcome.Error);
                return;
            }

            if (outcome.NoticeNeeded)
            {
                ArisenStudio.Extensions.UpdateExtensions.IsUpdateAvailable = true;
                AppHost.UpdateAvailable(true);
            }
        }

        private static async Task ShowWhatsNewAsync(ShellForm shell)
        {
            // Q-033, Q-034, Q-086: shown once per version, tracked by SettingsData.LastSeenVersion.
            string currentVersion = ArisenStudio.Extensions.UpdateExtensions.CurrentVersion.ToString();
            if (!WhatsNewPolicy.ShouldShowForVersion(AppHost.Settings.LastSeenVersion, currentVersion))
            {
                return;
            }

            GitHubReleaseData release = FirstRelease(ArisenStudio.Extensions.UpdateExtensions.AllReleases);
            if (release == null)
            {
                // Normal mode: LoadStartupDataAsync normally fills UpdateExtensions.AllReleases first. This fetch is the fallback
                // for when it did not, off the UI thread (one extra network request, normal mode only). Not stored back: the
                // flag logic below needs only the newest release.
                try
                {
                    IList<GitHubReleaseData> fetched = await Task.Run(
                        () => ArisenStudio.Extensions.UpdateExtensions.GetAllReleasesData(ArisenStudio.Extensions.HttpExtensions.GetStream));
                    release = FirstRelease(fetched);
                }
                catch (Exception ex)
                {
                    AppBootstrapper.LogError(ex, "Unable to load the release list for the What's New dialog.");
                    return;
                }
            }

            if (shell.IsDisposed)
            {
                return;
            }

            string body = release == null ? null : WhatsNewPolicy.FormatBody(release.Body);
            if (release == null || body == null)
            {
                // Nothing to show: keep the flag, so the "once" is not spent on an empty dialog.
                AppBootstrapper.LogError(null, "No release text is available for the What's New dialog; it stays pending.");
                return;
            }

            // The old code cleared the flag before showing the dialog. The settings are saved when the shell closes.
            AppHost.Settings.LastSeenVersion = currentVersion;

            using (WhatsNewDialog dialog = new WhatsNewDialog(WhatsNewPolicy.Title, WhatsNewPolicy.FormatSubtitle(release.Name, release.PublishedAt), body))
            {
                // D-46 (board 276, Balthus): the dialog takes the same Language hook the other dialogs use. Its texts are the
                // window title (WhatsNewPolicy.Title, the same in both apps) and the release text, so nothing is localised here
                // and the property is left at its default (English). The wiring is in place for when a key is added.
                dialog.Language = null;
                // Old ShowDataViewDialog also set MaximumSize and a size bump; DataViewDialog.OnLoad already sizes the form
                // to the text and caps its height at 90% of the work area, so they are left out.
                dialog.ShowDialog(shell);
            }
        }

        private static GitHubReleaseData FirstRelease(IList<GitHubReleaseData> releases)
        {
            return releases != null && releases.Count > 0 ? releases[0] : null;
        }

        // Gate between the server status check and the database load (owner of the offline/maintenance part: warnings4b).
        // StartupAsync waits here for one answer: true only when the status check said Up (D-63); false when offline,
        // under maintenance, or unreachable. That part calls CompleteRemoteRefresh from OnShellShownStartup after its
        // maintenance decision (and with false on the offline branch and in its catch). Until it does, the answer after
        // RemoteGateFallback is the internet check, which is the old behaviour.
        private static readonly TaskCompletionSource<bool> _remoteGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        private static readonly TimeSpan RemoteGateFallback = TimeSpan.FromSeconds(110);

        internal static void CompleteRemoteRefresh(bool allowRemote)
        {
            _ = _remoteGate.TrySetResult(allowRemote);
        }

        private static async Task<bool> WaitForRemoteRefreshAsync()
        {
            Task finished = await Task.WhenAny(_remoteGate.Task, Task.Delay(RemoteGateFallback));
            return finished == _remoteGate.Task ? _remoteGate.Task.Result : _internetConnected;
        }

        // Normal mode only (see Attach). Awaited by ShellController.OnFormShown after the shell is shown. The download and
        // the cache file I/O run on a thread-pool task. On success it fills DialogContext.Database, DialogContext.Categories,
        // AdapterContext.Catalog and the favourites and announcements in DashboardFeeds. On failure all stay as they were
        // (empty), the error is logged, and it is rethrown: ShellController then shows "Start-up failed: ..." in the status
        // strip, stays open, and skips its reload and its "Idling..." status write (Q-091).
        // allowRemote false: DatabaseClient reads the cached files only and makes no request (D-62).
        private static async Task LoadDatabaseAsync(AdapterContext adapters, DialogContext dialogs, DashboardFeeds feeds, bool allowRemote)
        {
            ArisenStudio.Database.DatabaseClient client;
            try
            {
                client = await Task.Run(() => ArisenStudio.Database.DatabaseClient.InitializeAsync(allowRemote));
            }
            catch (Exception ex)
            {
                string text = ResourceText.Get("UNABLE_LOAD_DATABASE", "Unable to load database.");
                AppBootstrapper.LogError(ex, text);
                throw new InvalidOperationException(text + " " + ex.Message, ex);
            }

            // Back on the UI thread (the await captured the shell's context). Assigned only on success.
            dialogs.Database = client;
            dialogs.Categories = client.CategoriesData;
            adapters.Catalog = DatabaseClientCatalogueAdapter.ToCatalog(client);
            FillDashboardFeeds(feeds, client);
        }

        // Favourites and announcements (old MainWindow.LoadOurFavoriteGames, LoadOurFavoriteMods, LoadAnnouncements). The old app
        // reads the same lists that DatabaseClient.InitializeAsync already fetched (DatabaseClient.cs:334-336), so this makes no
        // request. A list that failed to load is null on the client and becomes an empty list here.
        private static void FillDashboardFeeds(DashboardFeeds feeds, ArisenStudio.Database.DatabaseClient client)
        {
            List<DashboardFavoriteGameEntry> games = new List<DashboardFavoriteGameEntry>();
            if (client.FavoriteGames != null && client.FavoriteGames.Favorites != null)
            {
                foreach (ArisenStudio.Models.Dashboard.FavoriteGamesData.Favorite game in client.FavoriteGames.Favorites)
                {
                    if (game != null)
                    {
                        games.Add(new DashboardFavoriteGameEntry
                        {
                            Platform = ToDashboardPlatform(game.GetPlatform()),
                            CategoryId = game.CategoryId,
                            ImageUrl = game.ImageUrl
                        });
                    }
                }
            }
            feeds.FavoriteGames = games;

            List<DashboardFavoriteModEntry> mods = new List<DashboardFavoriteModEntry>();
            if (client.FavoriteMods != null && client.FavoriteMods.Favorites != null)
            {
                foreach (ArisenStudio.Models.Dashboard.FavoriteModsData.Favorite mod in client.FavoriteMods.Favorites)
                {
                    if (mod != null)
                    {
                        mods.Add(new DashboardFavoriteModEntry
                        {
                            Platform = ToDashboardPlatform(mod.GetPlatform()),
                            CategoryId = mod.CategoryId,
                            ModId = mod.ModId,
                            ModName = mod.Name
                        });
                    }
                }
            }
            feeds.FavoriteMods = mods;

            // Announcements (old MainWindow.LoadAnnouncements). Last-good cache (4.1, D-62/D-140, GO): when the fetch failed, the
            // last saved copy is used; a successful fetch is saved. The cache is on.
            const bool lastGoodEnabled = true;
            AnnouncementsLastGood lastGood = new AnnouncementsLastGood(lastGoodEnabled);
            ArisenStudio.Models.Dashboard.AnnouncementsData announcementsData = client.Announcements;
            if (announcementsData == null)
            {
                announcementsData = ReadLastGoodAnnouncements(lastGood);
            }
            else if (lastGood.Enabled)
            {
                lastGood.Save(UserFolders.AppData, JsonConvert.SerializeObject(announcementsData));
            }

            List<AnnouncementInfo> announcements = new List<AnnouncementInfo>();
            if (announcementsData != null && announcementsData.Announcements != null)
            {
                foreach (ArisenStudio.Models.Dashboard.AnnouncementsData.Announcement announcement in announcementsData.Announcements)
                {
                    if (announcement != null)
                    {
                        announcements.Add(new AnnouncementInfo
                        {
                            Id = announcement.Id,
                            Title = announcement.Title,
                            Message = announcement.Message,
                            DateStart = announcement.DateStart,
                            DateEnd = announcement.DateEnd
                        });
                    }
                }
            }
            feeds.Announcements = announcements;
        }

        // Reads the saved announcements after a failed fetch. Null when the cache is off, no copy exists, or the copy is not valid JSON.
        private static ArisenStudio.Models.Dashboard.AnnouncementsData ReadLastGoodAnnouncements(AnnouncementsLastGood lastGood)
        {
            if (!lastGood.Enabled)
            {
                return null;
            }

            string text = lastGood.Load(UserFolders.AppData);
            if (text == null)
            {
                return null;
            }

            try
            {
                return JsonConvert.DeserializeObject<ArisenStudio.Models.Dashboard.AnnouncementsData>(text);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static DashboardPlatform ToDashboardPlatform(ArisenStudio.Platform platform)
        {
            switch (platform)
            {
                case ArisenStudio.Platform.PS4: return DashboardPlatform.PS4;
                case ArisenStudio.Platform.XBOX360: return DashboardPlatform.Xbox360;
                default: return DashboardPlatform.PS3;
            }
        }

        // Normal mode only (StartupAsync). Waits for the remote-refresh gate first (WaitForRemoteRefreshAsync). The release list
        // is fetched only when remote refresh is allowed (D-62). A failed fetch is logged and leaves the change log silent; it
        // does not stop the database load, which reads the cache when remote is not allowed.
        private static async Task LoadStartupDataAsync(AdapterContext adapters, DialogContext dialogs, DashboardFeeds feeds)
        {
            bool allowRemote = await WaitForRemoteRefreshAsync();
            if (allowRemote)
            {
                try
                {
                    await ArisenStudio.Extensions.UpdateExtensions.LoadAllReleasesAsync();
                }
                catch (Exception ex)
                {
                    AppBootstrapper.LogError(ex, "Unable to load the release list for the change log.");
                }
            }

            await LoadDatabaseAsync(adapters, dialogs, feeds, allowRemote);
        }

        private static void StartIdleTimer(ShellForm shell)
        {
            StopIdleTimer();

            string idling = ResourceText.Get("STATUS_IDLING", "Idling...");
            IdleStatusTimer timer = new IdleStatusTimer();

            // Idle is raised on a thread-pool thread. AppHost.StatusChanged is static and has other subscribers, so hop to the
            // UI thread before raising it.
            timer.Idle += delegate
            {
                PostToShell(shell, delegate { AppHost.SetStatus(idling); });
            };

            // The old timer restarted only when SetStatus got an exception and a text other than the idle text.
            EventHandler<StatusEventArgs> onStatus = delegate (object sender, StatusEventArgs e)
            {
                try
                {
                    timer.RestartIfNeeded(e.Status, idling, e.Exception);
                }
                catch (Exception)
                {
                }
            };

            AppHost.StatusChanged += onStatus;
            _idleStatusHandler = onStatus;
            _idle = timer;
            timer.Start();
        }

        private static void StartCurrentGamePoll(ShellForm shell, ShellController controller)
        {
            StopCurrentGamePoll();

            IConsoleConnection connection = controller.Connection;
            if (connection == null)
            {
                return;
            }

            CurrentGamePoller poller = new CurrentGamePoller(
                delegate
                {
                    ConsoleProfile profile = connection.Profile;
                    return profile == null ? null : profile.Address;
                },
                delegate { return connection.WebManInstalled; });

            poller.GameRead += delegate (object sender, CurrentGameEventArgs e)
            {
                string caption = e.Caption;
                PostToShell(shell, delegate { shell.SetCurrentGame(caption); });
            };

            // Old rule: poll only while a console is connected and "always show the current game" is on. PS3 (webMAN) only:
            // the Xbox branch of the old poll is not ported, and PS4 has no webMAN.
            EventHandler apply = delegate
            {
                try
                {
                    ConsoleProfile profile = connection.Profile;
                    bool ps3 = connection.IsConnected && profile != null && profile.Platform == Platform.PS3;
                    poller.Apply(ps3, AppHost.Settings.AlwaysShowCurrentGamePlaying);
                }
                catch (Exception ex)
                {
                    AppBootstrapper.LogError(ex, "Unable to update the current-game poll.");
                }
            };

            connection.Changed += apply;
            _poller = poller;
            _pollConnection = connection;
            _pollConnectionChanged = apply;

            // Inert until a console is connected: nothing is connected at startup.
            apply(null, EventArgs.Empty);
        }

        private static void PostToShell(ShellForm shell, Action action)
        {
            if (shell == null || shell.IsDisposed || !shell.IsHandleCreated)
            {
                return;
            }

            Action guarded = delegate
            {
                try
                {
                    if (!shell.IsDisposed)
                    {
                        action();
                    }
                }
                catch (Exception ex)
                {
                    AppBootstrapper.LogError(ex, "A startup update on the UI thread failed.");
                }
            };

            if (!shell.InvokeRequired)
            {
                guarded();
                return;
            }

            try
            {
                shell.BeginInvoke(guarded);
            }
            catch (InvalidOperationException)
            {
                // The form closed between the check and the call.
            }
            catch (Exception ex)
            {
                AppBootstrapper.LogError(ex, "Unable to post a startup update to the UI thread.");
            }
        }

        // Normal mode only (see StartStartupBehaviours). Subscribes to the connection's Changed event, the same way the
        // current-game poll does. The PS3 adapters are built only for a connected PS3 profile with an address, so the
        // forms keep their "Unavailable..." defaults until then. The Changed event is raised on the UI thread.
        private static void WirePs3Adapters(ShellController controller, DialogContext dialogs)
        {
            StopPs3Wiring();

            IConsoleConnection connection = controller.Connection;
            if (connection == null || dialogs == null)
            {
                return;
            }

            EventHandler apply = delegate
            {
                try
                {
                    ApplyPs3Adapters(connection, dialogs);
                }
                catch (Exception ex)
                {
                    AppBootstrapper.LogError(ex, "Unable to update the PS3 console control and browser.");
                }
            };

            connection.Changed += apply;
            _ps3Connection = connection;
            _ps3ConnectionChanged = apply;

            apply(connection, EventArgs.Empty);
        }

        private static void ApplyPs3Adapters(IConsoleConnection connection, DialogContext dialogs)
        {
            ConsoleProfile profile = connection.Profile;
            bool ps3 = connection.IsConnected && profile != null && profile.Platform == Platform.PS3;
            string address = ps3 && !string.IsNullOrWhiteSpace(profile.Address) ? profile.Address.Trim() : null;

            // Rebuild only when the address changes: Changed can be raised for other reasons.
            if (address == _ps3Address)
            {
                return;
            }
            _ps3Address = address;

            if (address == null)
            {
                // Null keeps the forms' own defaults (DialogLauncher checks for null before it assigns).
                dialogs.Ps3ConsoleControl = null;
                dialogs.Ps3GameBrowser = null;
                return;
            }

            // Normal mode only: AllowNetwork is set here, once a PS3 console is connected. The constructors do no I/O.
            dialogs.Ps3ConsoleControl = new WebManPs3ConsoleControl(address) { AllowNetwork = !_smoke };
            dialogs.Ps3GameBrowser = new WebManPs3GameBrowser(address);
        }

        private static void StopPs3Wiring()
        {
            try
            {
                if (_ps3Connection != null && _ps3ConnectionChanged != null)
                {
                    _ps3Connection.Changed -= _ps3ConnectionChanged;
                }
            }
            catch (Exception ex)
            {
                AppBootstrapper.LogError(ex, "Unable to stop the PS3 wiring.");
            }
            _ps3ConnectionChanged = null;
            _ps3Connection = null;
            _ps3Address = null;
        }

        private static void StopIdleTimer()
        {
            try
            {
                if (_idleStatusHandler != null)
                {
                    AppHost.StatusChanged -= _idleStatusHandler;
                }
                if (_idle != null)
                {
                    _idle.Dispose();
                }
            }
            catch (Exception ex)
            {
                AppBootstrapper.LogError(ex, "Unable to stop the idle timer.");
            }
            _idleStatusHandler = null;
            _idle = null;
        }

        private static void StopCurrentGamePoll()
        {
            try
            {
                if (_pollConnection != null && _pollConnectionChanged != null)
                {
                    _pollConnection.Changed -= _pollConnectionChanged;
                }
                if (_poller != null)
                {
                    _poller.Dispose();
                }
            }
            catch (Exception ex)
            {
                AppBootstrapper.LogError(ex, "Unable to stop the current-game poll.");
            }
            _pollConnectionChanged = null;
            _pollConnection = null;
            _poller = null;
        }

        // Closes the PS3 FTP session. A session that is still connected is closed by ShellController on form closing as well;
        // closing twice is harmless.
        private static void CloseFtpSession()
        {
            Ps3FtpSession session = _ftpSession;
            _ftpSession = null;
            if (session == null)
            {
                return;
            }

            try
            {
                session.Close();
            }
            catch (Exception ex)
            {
                AppBootstrapper.LogError(ex, "Unable to close the FTP session.");
            }
        }

        private static void OnShellClosedCleanup(object sender, FormClosedEventArgs e)
        {
            CleanUpStartup();
        }

        private static void OnShellDisposedCleanup(object sender, EventArgs e)
        {
            CleanUpStartup();
        }

        // Idempotent. Runs on FormClosed, and on Disposed for a shell that is disposed without being closed. The guard is
        // released on the thread that acquired it (the UI thread).
        private static void CleanUpStartup()
        {
            ShellForm shell = _startupShell;
            _startupShell = null;

            if (shell != null)
            {
                try
                {
                    shell.Shown -= OnShellShownStartup;
                    shell.FormClosed -= OnShellClosedCleanup;
                    shell.Disposed -= OnShellDisposedCleanup;
                }
                catch (Exception ex)
                {
                    AppBootstrapper.LogError(ex, "Unable to unhook the startup handlers.");
                }
            }

            StopCurrentGamePoll();
            StopPs3Wiring();
            CloseFtpSession();
            _consoleConnection = null;
            StopIdleTimer();

            SingleInstanceGuard guard = _guard;
            _guard = null;
            if (guard != null)
            {
                try
                {
                    guard.Dispose();
                }
                catch (Exception ex)
                {
                    AppBootstrapper.LogError(ex, "Unable to release the single-instance guard.");
                }
            }
        }

        // ====================================================================================================

        // News and the change log are wired here. Normal mode only: smoke mode leaves NewsLoader and ReleasesProvider null,
        // so the dashboard makes no request (news shows "News is not available right now."; the change log stays silent).
        // Favourites and announcements are filled by LoadDatabaseAsync after the database load (normal mode only).
        // The loaders are created here, not in a constructor of a page or adapter, and their network calls run only when
        // the dashboard asks.
        private static DashboardFeeds BuildDashboardFeeds(bool smokeMode)
        {
            DashboardFeeds feeds = new DashboardFeeds();

            if (!smokeMode)
            {
                // Downloads total (old UpdateExtensions.StatsData, read by MainWindow.cs:1923 for the statistics card). The old app
                // fetched it when the class loaded; here it is fetched once in the background at start-up and read by the card. Until
                // the fetch completes, or if it fails, the total is 0, as the old app showed when the stats file was unavailable.
                // The fetch touches no UI object: it only assigns the static StatsData; a failure is logged to the file (no dialog)
                // and the total stays 0. The thread is a thread-pool thread, so it does not hold up exit. The request timeout is 5 minutes.
                if (ArisenStudio.Forms.Dashboard.DownloadsTotalRules.ShouldFetch(smokeMode))
                {
                    System.Threading.Tasks.Task.Run(delegate
                    {
                        try
                        {
                            ArisenStudio.Extensions.UpdateExtensions.StatsData =
                                ArisenStudio.Extensions.UpdateExtensions.GetDownloadStats(ArisenStudio.Extensions.HttpExtensions.GetStream);
                        }
                        catch (Exception ex)
                        {
                            AppBootstrapper.LogError(ex, "Could not load the download statistics.");
                        }
                    });
                }
                feeds.TotalDownloads = delegate
                {
                    var stats = ArisenStudio.Extensions.UpdateExtensions.StatsData;
                    return ArisenStudio.Forms.Dashboard.DownloadsTotalRules.ValueOf(stats != null, stats == null ? 0 : stats.TotalDownloads);
                };

                NewsFeedLoader newsLoader = new NewsFeedLoader();
                feeds.NewsLoader = async delegate
                {
                    IList<NewsEntry> entries = await newsLoader.LoadAsync();
                    if (newsLoader.StatusMessage != null)
                    {
                        AppBootstrapper.LogError(newsLoader.LastError, newsLoader.StatusMessage);

                        // LoadAsync returns an empty list on failure. Throw so DashboardPage shows the status
                        // instead of leaving the news area silent.
                        if (newsLoader.LastError != null)
                        {
                            throw new InvalidOperationException("News is not available right now.", newsLoader.LastError);
                        }

                        if (entries.Count == 0)
                        {
                            throw new InvalidOperationException(newsLoader.StatusMessage);
                        }
                    }
                    return entries;
                };
                feeds.ReleasesProvider = ChangeLogReleases;

                // Favourite covers (old MainWindow.FavoriteModItem, MainWindow.cs:1642-1649): the same GetImageFromUrl call,
                // then the same 0.30 brightness. It runs on a thread-pool task so the UI thread does not wait. A cover that
                // fails gives null, so the tile keeps the placeholder it has with no cover. No cache, as in the old app.
                feeds.ImageLoader = delegate (string url)
                {
                    return Task.Run<System.Drawing.Image>(delegate ()
                    {
                        try
                        {
                            using (System.Drawing.Image raw = ArisenStudio.Extensions.HttpExtensions.GetImageFromUrl(url))
                            {
                                return ArisenStudio.Extensions.ImageExtensions.AdjustBrightness(raw, 0.30F);
                            }
                        }
                        catch (Exception ex)
                        {
                            AppBootstrapper.LogError(ex, "Could not load a favourite cover: " + url);
                            return null;
                        }
                    });
                };
            }

            return feeds;
        }

        // Reads UpdateExtensions.AllReleases, which LoadStartupDataAsync fills at startup. Until it is filled, or when the
        // fetch failed, this throws NotSupportedException, and DashboardPage shows the card with no status text.
        private static IList<ReleaseInfo> ChangeLogReleases()
        {
            List<GitHubReleaseData> all = ArisenStudio.Extensions.UpdateExtensions.AllReleases;
            if (all == null)
            {
                throw new NotSupportedException("The release list is not loaded.");
            }

            List<ReleaseInfo> releases = new List<ReleaseInfo>(all.Count);
            foreach (GitHubReleaseData release in all)
            {
                releases.Add(new ReleaseInfo { Name = release.Name, Body = release.Body, PublishedAt = release.PublishedAt.DateTime });
            }
            return releases;
        }

        private static AdapterContext BuildAdapterContext(string settingsPath)
        {
            AdapterContext context = new AdapterContext();

            // Empty catalog: every data source returns empty lists until the host fills it after a database load.
            context.Catalog = new DatabaseCatalog();

            // SettingsProvider stays null: the adapters read AppHost.Settings each time (it is replaced by LoadSettings).
            // ProfileProvider: the connected profile, but only a PS3 profile (resolution B, owner decision): the PS3-only console
            // classes treat every profile they are given as a PS3, so a connected PS4 gives null here, as smoke mode does. Null in
            // smoke mode and when nothing is connected, so console work reports "no console profile". Before this change it always
            // returned null.
            context.ProfileProvider = delegate
            {
                // Settled Q-061 (GRANT 7 fix): the connection's profile is used only while a console is connected.
                IConsoleConnection connection = _consoleConnection;
                return ArisenStudio.Services.Adapters.TransferProfileRules.ProfileFor(
                    connection != null && connection.IsConnected,
                    connection == null ? null : connection.Profile);
            };

            context.SaveSettings = delegate { AppHost.SaveSettings(settingsPath); };

            context.BackupFiles = _backupFiles;
            context.SaveBackupFiles = delegate { SaveBackupFiles(); };

            return context;
        }

        private static DialogContext BuildDialogContext(AdapterContext adapters, bool smokeMode)
        {
            // Normal mode: the PS3 FTP session's client, which exists only after a user connect has succeeded (Ps3FtpSession.GetClient).
            // Smoke mode: no session, so the provider answers null. FtpService and the adapters built on it then fail with
            // "There is no FTP connection to the console." and open nothing.
            Func<AsyncFtpClient> clientProvider = delegate
            {
                Ps3FtpSession session = _ftpSession;
                return session == null ? null : session.GetClient();
            };

            FtpService ftp = new FtpService(clientProvider, null);

            // webMAN "Installed ..." popups (old TransferDialog.cs:400-402 and the other popup sites, guarded by the old
            // MainWindow.IsWebManInstalled). The gate reads the connected profile and the flag the connection recorded at
            // connect, and Ps3WebManPresence.CreatePopupGate answers false for any profile that is not a connected PS3.
            // No connection (smoke mode): the hook stays null, so no popup is sent.
            Ps3TransferHooks transferHooks = new Ps3TransferHooks();
            if (!smokeMode)
            {
                // Cross-area (GRANT 5), MW1-039: the local USB device picker for "Install mods to a USB device". The list is
                // the one the install read (RemovableMountsIo). No dialog in smoke mode (the hook stays null there).
                transferHooks.ChooseLocalUsbRoot = delegate (IList<ArisenStudio.Extensions.ListItem> devices, ArisenStudio.Forms.Dialogs.ITransferHost host)
                {
                    ArisenStudio.Extensions.ListItem chosen = ArisenStudio.Forms.Tools.ToolFormSupport.PickFromList(null, "USB Devices", devices);
                    return Task.FromResult(chosen == null ? null : chosen.Value);
                };

                // Region picker (old TransferDialog game-region choice when no region is remembered). Without it the PS3 transfer
                // throws "no region picker is connected", so the list is offered here. The chosen value is the region text.
                transferHooks.ChooseGameRegion = delegate (CategoryItem category, ArisenStudio.Forms.Dialogs.ITransferHost host)
                {
                    // Only the regions the category lists (CategoryItem.Regions), so the choice is one the mod can use.
                    List<ArisenStudio.Extensions.ListItem> regions = new List<ArisenStudio.Extensions.ListItem>();
                    if (category != null && category.Regions != null)
                    {
                        foreach (string region in category.Regions)
                        {
                            regions.Add(new ArisenStudio.Extensions.ListItem { Name = region, Value = region });
                        }
                    }
                    if (regions.Count == 0)
                    {
                        return Task.FromResult<string>(null);
                    }
                    ArisenStudio.Extensions.ListItem picked = ArisenStudio.Forms.Tools.ToolFormSupport.PickFromList(null, "Game Region", regions);
                    return Task.FromResult(picked == null ? null : picked.Value);
                };

                // User profile picker (old FtpExtensions.GetUserProfileIdAsync asks for one when more than one profile exists).
                transferHooks.ChooseUserProfile = delegate (IList<ArisenStudio.Extensions.ListItem> profiles, ArisenStudio.Forms.Dialogs.ITransferHost host)
                {
                    ArisenStudio.Extensions.ListItem chosen = ArisenStudio.Forms.Tools.ToolFormSupport.PickFromList(null, "User Profile", profiles);
                    return Task.FromResult(chosen == null ? null : chosen.Value);
                };
            }
            IConsoleConnection connection = _consoleConnection;
            if (connection != null)
            {
                transferHooks.IsWebManInstalled = Ps3WebManPresence.CreatePopupGate(delegate { return connection.Profile; }, delegate { return connection.WebManInstalled; });
            }

            // One transfer object for the whole dialog context, so the upload hook below and the dialogs use the same FTP path.
            Ps3FileTransfer fileTransfer = new Ps3FileTransfer(ftp, clientProvider);

            DialogContext dialogs = new DialogContext
            {
                // Categories and Database stay null here: LoadDatabaseAsync sets both after the database load (normal mode).
                // Until then the details dialogs and the controller handle null the way the old app did before a database load.
                BackupFiles = _backupFiles,
                SaveBackupFiles = delegate { SaveBackupFiles(); },
                // Smoke mode is offline: no PS3 transfer operations, so an Install dialog falls back to "Connect to a console first".
                TransferOperations = smokeMode ? null : new Ps3TransferConsoleOperations(adapters, ftp, transferHooks),
                Ps3FileTransfer = fileTransfer,
                // Read the catalog on each call: the host replaces its members after a database load.
                TitleIdToTitle = delegate (string titleId)
                {
                    Func<string, string> map = adapters.Catalog.TitleIdToTitle;
                    return map != null ? map(titleId) : titleId;
                }
                // Ps3ConsoleControl and Ps3GameBrowser: set by WirePs3Adapters (normal mode, connected PS3 profile only); until then
                // the forms keep their "Unavailable..." defaults. XboxConsole, XboxPackageFactory: no implementation exists; the forms keep their
                // "Unavailable..." defaults. ConnectedProfile, IsConsoleConnected, SaveSettings, SetStatus, ConnectConsole,
                // ScanXboxConsoles, ConsoleAddress and Language are filled in by ShellController.Attach when left null.
            };

            // The download transfers and the cheats fetch read these two flags. They are set on every build, so a
            // normal-mode build clears them again.
            ArisenStudio.Forms.Dialogs.TransferDownloadOperations.NetworkDisabled = smokeMode;
            ArisenStudio.Forms.Dialogs.Details.GameCheatsDialog.NetworkDisabled = smokeMode;
            // D-10: the file download in HttpExtensions is off in smoke runs too.
            ArisenStudio.Extensions.HttpExtensions.NetworkDisabled = smokeMode;
            // Cross-area (GRANT 12, Delaunay): the PS3 Game Launcher's list request is off in smoke runs.
            ArisenStudio.Forms.Tools.PS3.GameLauncher.NetworkDisabled = smokeMode;

            if (!smokeMode)
            {
                // Cross-area (granted, Delaunay): the PS3 GameRegions Detect and GameUpdatesFinder Install hooks. Normal mode only,
                // so smoke mode keeps them null and makes no FTP call. The cheat and patch writers stay null: no PS3MAPI or
                // Xbox memory-write client exists in the port (see the owner decisions in the Delaunay notes).
                dialogs.Ps3DirectoryExists = delegate (string consolePath) { return ConsoleDirectoryExistsAsync(ftp, consolePath); };
                dialogs.Ps3UploadFile = delegate (string localFile, string consoleFile) { return ConsoleUploadAsync(fileTransfer, localFile, consoleFile); };

                // No endpoint: HttpScreenshotUploader refuses to upload ("not configured") until the user supplies one.
                dialogs.ScreenshotUploader = new HttpScreenshotUploader(new ScreenshotUploadOptions(), ArisenStudio.Extensions.HttpExtensions.CreateStrictHttpClient());
            }

            return dialogs;
        }

        /// <summary>
        /// Cross-area (granted, Delaunay). D-169 for directory probes: a console directory is probed only when
        /// ConsolePathGuard accepts it as a folder path. Refused paths are never sent to the console.
        /// </summary>
        internal static bool ConsoleDirectoryProbeAllowed(string consolePath)
        {
            return !string.IsNullOrEmpty(consolePath) && ArisenStudio.Services.Extra.ConsolePathGuard.IsSafeConsoleFolder(consolePath);
        }

        /// <summary>
        /// Cross-area (granted, Delaunay). D-169 for uploads: the remote path must pass ConsolePathGuard as a file path.
        /// </summary>
        internal static bool ConsoleUploadRemotePathAllowed(string consoleFile)
        {
            return !string.IsNullOrEmpty(consoleFile) && ArisenStudio.Services.Extra.ConsolePathGuard.IsSafeConsoleFilePath(consoleFile);
        }

        /// <summary>
        /// Cross-area (granted, Delaunay). Asks FTP whether a console directory exists. A refused path returns false and sends nothing.
        /// A dropped connection also returns false (FtpService logs it).
        /// </summary>
        private static async Task<bool> ConsoleDirectoryExistsAsync(FtpService ftp, string consolePath)
        {
            if (!ConsoleDirectoryProbeAllowed(consolePath))
            {
                return false;
            }

            return await ftp.DirectoryExistsAsync(consolePath);
        }

        /// <summary>
        /// Cross-area (granted, Delaunay). Uploads one local file to a console path. Refuses an unsafe remote path or local name
        /// (D-169, D-170) before any FTP call, and throws so the form can show the failure.
        /// </summary>
        private static Task ConsoleUploadAsync(Ps3FileTransfer transfer, string localFile, string consoleFile)
        {
            if (!ConsoleUploadRemotePathAllowed(consoleFile))
            {
                throw new InvalidOperationException("The console path is not safe, so nothing was uploaded: " + consoleFile);
            }

            if (string.IsNullOrEmpty(localFile) || !SafePath.IsSafeChildName(Path.GetFileName(localFile)))
            {
                throw new InvalidOperationException("The local file name is not safe, so nothing was uploaded.");
            }

            return transfer.UploadFileAsync(localFile, consoleFile);
        }

        private static BackupFilesData LoadBackupFiles(string path)
        {
            if (!string.IsNullOrEmpty(path))
            {
                try
                {
                    if (File.Exists(path))
                    {
                        BackupFilesData loaded = JsonConvert.DeserializeObject<BackupFilesData>(File.ReadAllText(path));
                        if (loaded != null)
                        {
                            return loaded;
                        }
                    }
                }
                catch (Exception ex)
                {
                    AppBootstrapper.LogError(ex, "Unable to load the backup files data; starting with an empty list.");
                }
            }

            return new BackupFilesData();
        }

        private static void SaveBackupFiles()
        {
            // Smoke mode: no path, so records stay in memory.
            if (string.IsNullOrEmpty(_backupFilesPath) || _backupFiles == null)
            {
                return;
            }

            try
            {
                string directory = Path.GetDirectoryName(_backupFilesPath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllText(_backupFilesPath, JsonConvert.SerializeObject(_backupFiles));
            }
            catch (Exception ex)
            {
                AppBootstrapper.LogError(ex, "Unable to save the backup files data.");
                AppHost.SetStatus("Unable to save the backup files data: " + ex.Message, ex);
            }
        }
    }
}

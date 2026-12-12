using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using ArisenStudio.Constants;
using ArisenStudio.Extensions;
using ArisenStudio.Forms.Dashboard;
using ArisenStudio.Forms.Dialogs;
using ArisenStudio.Forms.Pages;
using ArisenStudio.Forms.Pages.Library;
using ArisenStudio.Io;
using ArisenStudio.Models.Database;
using ArisenStudio.Models.GameData.PS3;
using ArisenStudio.Models.Resources;
using ArisenStudio.Runtime;
using ArisenStudio.Runtime.Startup;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Shell.Wiring
{
    /// <summary>
    /// Binds the existing <see cref="ShellForm" /> to the pages, the dashboard, the dialogs and the services without
    /// editing ShellForm. One call does it all:
    /// <code>
    /// ShellForm shell = new ShellForm();
    /// ShellController controller = new ShellController();
    /// controller.Attach(shell, services);   // before Application.Run(shell)
    /// Application.Run(shell);
    /// </code>
    /// Attach loads the settings, replaces the placeholder pages with the real ones (PageHost.RegisterPage under the
    /// same keys), sets <see cref="ShellForm.ResolvePageKey" />, subscribes to <see cref="ShellForm.RibbonCommandRequested" />,
    /// <see cref="AppHost.StatusChanged" />, <see cref="AppHost.UpdateAvailableChanged" /> and the form's Shown,
    /// FormClosing and FormClosed events, and unsubscribes everything again when the form closes.
    /// <para>
    /// The shell makes no other call into the controller. Optional calls: <see cref="ApplyLanguage" /> after the host
    /// changed <see cref="ShellServices.Localizer" />, <see cref="RebindSettings" /> after the host replaced
    /// AppHost.Settings, <see cref="SaveSettings" />, <see cref="ReloadActivePage" />. UI thread only. Nothing here was
    /// compiled or run.
    /// </para>
    /// </summary>
    internal sealed class ShellController
    {
        private ShellForm _form;
        private ShellServices _services;

        /// <summary>Set by FullShellIntegration from its single internet check (before Attach). StartupAsync still runs when false so offline start loads cached data via the remote-refresh gate (D-62).</summary>
        internal bool InternetCheckPassed { get; set; }

        private DialogContext _dialogs;
        private IConsoleConnection _connection;
        private string _settingsPath;
        private bool _attached;

        /// <summary>
        /// Gate for the browser launch of the Virtual Controller page. Default false: a new controller opens nothing until the
        /// host sets it (FullShellIntegration sets it to false in smoke mode). Old MainWindow.cs:1021-1026 had no gate.
        /// </summary>
        internal bool BrowserLaunchAllowed { get; set; }

        /// <summary>
        /// Gate for the Clear and Restart relaunch (ledger MW2-063). Default false: a new controller restarts nothing until the
        /// host sets it. FullShellIntegration sets it to false in smoke mode.
        /// </summary>
        internal bool RestartAllowed { get; set; }

        /// <summary>
        /// Gate for the local cache clear (the close-time setting and the Clear and Restart button). FullShellIntegration sets it
        /// to !smokeMode, so a smoke run never deletes the real user cache. The default keeps the behaviour of other hosts.
        /// </summary>
        internal bool CacheClearAllowed { get; set; } = true;

        // Old MainWindow.Platform was set by SetPlatform/SetStatusConsole and never reset on disconnect. True once a console
        // is connected or a profile is picked with Change Profile. Gates PS4 Game Mods (old :10269, hidden at launch :489).
        private bool _consoleEngaged;

        private DashboardPage _dashboard;
        private DownloadsPage _downloadsPage;
        private InstalledFilesPage _installedPage;
        private FileManagerPage _fileManagerPage;
        private SettingsPage _settingsPage;
        private readonly Dictionary<string, LibraryPageBase> _library = new Dictionary<string, LibraryPageBase>();
        private readonly Dictionary<string, Control> _pageByKey = new Dictionary<string, Control>();

        // ====================================================================================================
        // Public surface
        // ====================================================================================================

        /// <summary>True between Attach and the form closing.</summary>
        public bool IsAttached
        {
            get { return _attached; }
        }

        /// <summary>The dialog context in use (the one in the services, or the one the controller created).</summary>
        public DialogContext Dialogs
        {
            get { return _dialogs; }
        }

        /// <summary>The connection in use.</summary>
        public IConsoleConnection Connection
        {
            get { return _connection; }
        }

        /// <summary>
        /// Attaches the controller to the shell. Call once, on the UI thread, after <c>new ShellForm()</c> and before the form
        /// is shown (Application.Run), so the form's own Load handler already reloads the dashboard from the real data source.
        /// </summary>
        /// <param name="form">The shell. Its Navigation, Pages, Ribbon, About and RibbonCommandRequested members are used.</param>
        /// <param name="services">Data sources and hooks; null means all defaults (empty pages, no console, English).</param>
        /// <param name="dashboard">
        /// The dashboard page the shell created. ShellForm keeps it in a private field and has no property for it. When
        /// null the controller reads the private field "_dashboard" by reflection; when that fails too the dashboard is
        /// left unbound (stub data source) and the status strip says so. Passing it is better: add
        /// <c>internal DashboardPage Dashboard { get { return _dashboard; } }</c> to ShellForm (one line, not made here).
        /// </param>
        public void Attach(ShellForm form, ShellServices services, DashboardPage dashboard = null)
        {
            if (form == null)
            {
                throw new ArgumentNullException("form");
            }
            if (_attached)
            {
                throw new InvalidOperationException("ShellController is already attached.");
            }

            _form = form;
            _services = services ?? new ShellServices();
            _connection = _services.Connection ?? new NullConsoleConnection();
            _settingsPath = string.IsNullOrEmpty(_services.SettingsPath) ? UserFolders.SettingsData : _services.SettingsPath;

            // 1. Settings first: every page binds to AppHost.Settings.
            if (_services.LoadSettingsOnAttach)
            {
                if (!AppHost.LoadSettings(_settingsPath))
                {
                    _form.SetStatusText("Settings not loaded, using defaults.");
                }
            }

            // 2. Dialog context.
            BuildDialogContext();

            // 3. Pages and dashboard.
            CreatePages();
            BindDashboard(dashboard);

            // 4. Shell hooks and subscriptions.
            _form.ResolvePageKey = ResolvePageKey;
            _form.RibbonCommandRequested += OnRibbonCommandRequested;
            _form.Shown += OnFormShown;
            _form.FormClosing += OnFormClosing;
            _form.FormClosed += OnFormClosed;
            AppHost.StatusChanged += OnAppStatusChanged;
            AppHost.UpdateAvailableChanged += OnUpdateAvailableChanged;
            _connection.Changed += OnConnectionChanged;
            _attached = true;

            // 5. Initial state.
            ApplySettingsToPages();
            if (_services.Localizer != null)
            {
                ApplyLanguage();
            }
            ApplyConnectionState(false);
            SyncRibbonChecks();
            _form.SetUpdateAvailable(UpdateExtensions.IsUpdateAvailable);
        }

        /// <summary>
        /// Gives every page and the nav captions the current <see cref="ShellServices.Localizer" /> (old ApplyLanguage,
        /// ledger MW2-029). Call it after the host switched the language. The old resource has keys only for 11 of the
        /// 14 nav leaves (NAVIGATION_DASHBOARD, _INSTALLED_FILES, _DOWNLOADS, _FILE_MANAGER, _SETTINGS, _GAME_MODS,
        /// _HOMEBREW, _RESOURCES, _PACKAGES, _GAME_SAVES, _GAME_CHEATS); the other leaves and the two groups keep their
        /// English captions unless the host's localizer answers NAVIGATION_CUSTOM_MODS, NAVIGATION_TRAINERS,
        /// NAVIGATION_GAMES, NAVIGATION_GENERAL or NAVIGATION_LIBRARY (those four-plus keys are guesses).
        /// </summary>
        public void ApplyLanguage()
        {
            Func<string, string> localizer = _services.Localizer;

            _downloadsPage.Localizer = localizer;
            _installedPage.Localizer = localizer;
            _fileManagerPage.Localizer = localizer;
            _settingsPage.Localizer = localizer;
            foreach (LibraryPageBase page in _library.Values)
            {
                page.Localizer = localizer;
            }
            if (_dashboard != null)
            {
                _dashboard.Localizer = localizer;
            }

            _downloadsPage.ApplyLanguage();
            _installedPage.ApplyLanguage();
            _fileManagerPage.ApplyLanguage();
            _settingsPage.ApplyLanguage();
            foreach (LibraryPageBase page in _library.Values)
            {
                page.ApplyLanguage();
            }
            if (_dashboard != null)
            {
                _dashboard.ApplyLanguage();
            }

            SetLeafCaption(ShellPageKeys.Dashboard, "NAVIGATION_DASHBOARD");
            SetLeafCaption(ShellPageKeys.InstalledFiles, "NAVIGATION_INSTALLED_FILES");
            SetLeafCaption(ShellPageKeys.Downloads, "NAVIGATION_DOWNLOADS");
            SetLeafCaption(ShellPageKeys.FileManager, "NAVIGATION_FILE_MANAGER");
            SetLeafCaption(ShellPageKeys.Settings, "NAVIGATION_SETTINGS");
            SetLeafCaption(ShellPageKeys.GameMods, "NAVIGATION_GAME_MODS");
            SetLeafCaption(ShellPageKeys.Homebrew, "NAVIGATION_HOMEBREW");
            SetLeafCaption(ShellPageKeys.Resources, "NAVIGATION_RESOURCES");
            SetLeafCaption(ShellPageKeys.PkgStore, "NAVIGATION_PACKAGES");
            SetLeafCaption(ShellPageKeys.GameSaves, "NAVIGATION_GAME_SAVES");
            SetLeafCaption(ShellPageKeys.GameCheats, "NAVIGATION_GAME_CHEATS");
            SetLeafCaption(ShellPageKeys.CustomMods, "NAVIGATION_CUSTOM_MODS");
            SetLeafCaption(ShellPageKeys.Trainers, "NAVIGATION_TRAINERS");
            SetLeafCaption(ShellPageKeys.Games, "NAVIGATION_GAMES");
            SetGroupCaption(ShellForm.GroupGeneral, "NAVIGATION_GENERAL");
            SetGroupCaption(ShellForm.GroupLibrary, "NAVIGATION_LIBRARY");
        }

        /// <summary>Call after the host replaced AppHost.Settings (for example by AppHost.LoadSettings): rebinds the Settings page and the display flags.</summary>
        public void RebindSettings()
        {
            _settingsPage.Settings = AppHost.Settings;
            ApplySettingsToPages();
            ApplyConnectionState(false);
            SyncRibbonChecks();
        }

        /// <summary>Saves AppHost.Settings to the settings path. Returns false on failure (AppHost already reported the reason).</summary>
        public bool SaveSettings()
        {
            return AppHost.SaveSettings(_settingsPath);
        }

        /// <summary>Re-runs OnPageShown of the visible page (reload from its data source).</summary>
        public void ReloadActivePage()
        {
            string key = _form.Pages.ActiveKey;
            Control page;
            if (key != null && _pageByKey.TryGetValue(key, out page))
            {
                IShellPage shellPage = page as IShellPage;
                if (shellPage != null)
                {
                    shellPage.OnPageShown();
                }
            }
        }

        // ====================================================================================================
        // Setup
        // ====================================================================================================

        private void BuildDialogContext()
        {
            _dialogs = _services.Dialogs ?? new DialogContext();
            _dialogs.GameSaveRowStatus = SetGameSaveRowStatus;

            if (_dialogs.ConnectedProfile == null)
            {
                // Old MainWindow.ConsoleProfile: the connected profile, else the default one.
                _dialogs.ConnectedProfile = delegate
                {
                    ConsoleProfile connected = _connection.IsConnected ? _connection.Profile : null;
                    return connected ?? EffectiveProfile();
                };
            }
            if (_dialogs.IsConsoleConnected == null)
            {
                _dialogs.IsConsoleConnected = delegate { return _connection.IsConnected; };
            }
            if (_dialogs.SaveSettings == null)
            {
                _dialogs.SaveSettings = delegate { SaveSettings(); };
            }
            if (_dialogs.SetStatus == null)
            {
                _dialogs.SetStatus = delegate (string text) { _form.SetStatusText(text); };
            }
            if (_dialogs.ConnectConsole == null)
            {
                _dialogs.ConnectConsole = delegate { RunSafe(ConnectFlowAsync()); };
            }
            if (_dialogs.ScanXboxConsoles == null)
            {
                _dialogs.ScanXboxConsoles = delegate { return _connection.ScanXboxConsoles(); };
            }
            if (_dialogs.ConsoleAddress == null)
            {
                _dialogs.ConsoleAddress = delegate
                {
                    ConsoleProfile profile = _dialogs.Profile();
                    return profile == null ? null : profile.Address;
                };
            }
            if (_dialogs.Language == null)
            {
                _dialogs.Language = _services.Language;
            }
        }

        private void CreatePages()
        {
            // Library pages (LibraryPageBase subclasses). Each leaf key is also its page key.
            AddLibrary(ShellPageKeys.CustomMods, new CustomModsPage());
            AddLibrary(ShellPageKeys.GameMods, new GameModsPage());
            AddLibrary(ShellPageKeys.Homebrew, new HomebrewPage());
            AddLibrary(ShellPageKeys.Trainers, new TrainersPage());
            ResourcesPage resourcesPage = new ResourcesPage();
            AddLibrary(ShellPageKeys.Resources, resourcesPage);
            resourcesPage.RowClicked += (s, e) => OpenDetails(e.Item.Tag);
            AddLibrary(ShellPageKeys.PkgStore, new PkgStorePage());
            AddLibrary(ShellPageKeys.Games, new GamesPage());
            AddLibrary(ShellPageKeys.GameSaves, new GameSavesPage());
            AddLibrary(ShellPageKeys.GameCheats, new GameCheatsPage());

            _downloadsPage = new DownloadsPage();
            _downloadsPage.DataSource = _services.Downloads;
            _downloadsPage.OpenFolderRequested += (s, e) => OpenExternal(e.Item);
            _downloadsPage.RevealFileRequested += (s, e) => OpenExternal(SafeDirectoryName(e.Item));
            _downloadsPage.ViewDetailsRequested += OnDownloadDetailsRequested;
            _downloadsPage.DeleteAllRequested += OnDownloadsDeleteAll;
            _downloadsPage.DownloadDeleted += (s, e) => SaveSettings();
            _downloadsPage.StatusMessage += OnPageStatus;
            Register(ShellPageKeys.Downloads, _downloadsPage);

            _installedPage = new InstalledFilesPage();
            _installedPage.DataSource = _services.InstalledFiles;
            _installedPage.ViewDetailsRequested += OnInstalledDetailsRequested;
            _installedPage.UninstallRequested += OnInstalledUninstallRequested;
            _installedPage.RecordForgotten += (s, e) => SaveSettings();
            _installedPage.StatusMessage += OnPageStatus;
            Register(ShellPageKeys.InstalledFiles, _installedPage);

            _fileManagerPage = new FileManagerPage();
            _fileManagerPage.OpenFolderRequested += (s, e) => OpenExternal(e.Item);
            _fileManagerPage.LocalPathChanged += OnLocalPathChanged;
            _fileManagerPage.ConsolePathChanged += OnConsolePathChanged;
            _fileManagerPage.AddToModulesRequested += OnAddToModulesRequested;
            _fileManagerPage.StatusMessage += OnPageStatus;
            Register(ShellPageKeys.FileManager, _fileManagerPage);

            _settingsPage = new SettingsPage();
            _settingsPage.DiscordAvailable = _services.DiscordAvailable;
            _settingsPage.Settings = AppHost.Settings;
            _settingsPage.SettingChanged += OnSettingChanged;
            _settingsPage.LanguageChanged += OnLanguageChanged;
            _settingsPage.DiscordSettingsChanged += OnDiscordSettingsChanged;
            _settingsPage.LinkRequested += (s, e) => OpenWebLinkInBrowser(e.Item);
            _settingsPage.ClearCacheRequested += OnClearCacheRequested;
            Register(ShellPageKeys.Settings, _settingsPage);
        }

        private void AddLibrary(string key, LibraryPageBase page)
        {
            page.DataSource = _services.Library;
            page.DetailsRequested += (s, e) => OpenDetails(e.Item.Tag);
            page.DownloadRequested += (s, e) => OnLibraryTransfer(page, e.Item, null);
            page.InstallRequested += (s, e) => OnLibraryTransfer(page, e.Item, true);
            page.UninstallRequested += (s, e) => OnLibraryTransfer(page, e.Item, false);
            page.AddCustomModRequested += (s, e) => { DialogLauncher.ShowNewCustomMod(_form, _dialogs, null, false); ReloadActivePage(); };
            page.EditCustomModRequested += (s, e) => { DialogLauncher.ShowNewCustomMod(_form, _dialogs, e.Item == null ? null : e.Item.Tag as CustomItemData, true); ReloadActivePage(); };
            page.CustomModDeleted += (s, e) => SaveSettings();
            page.FavoriteAdded += (s, e) => SaveSettings();
            page.StatusMessage += OnPageStatus;
            _library[key] = page;
            Register(key, page);
        }

        private void Register(string key, Control page)
        {
            _pageByKey[key] = page;
            _form.Pages.RegisterPage(key, page);
        }

        private void BindDashboard(DashboardPage dashboard)
        {
            DashboardPage page = dashboard;
            if (page == null)
            {
                // ShellForm keeps the dashboard in a private field and exposes no property (see the Attach documentation).
                FieldInfo field = typeof(ShellForm).GetField("_dashboard", BindingFlags.Instance | BindingFlags.NonPublic);
                if (field != null)
                {
                    page = field.GetValue(_form) as DashboardPage;
                }
            }
            if (page == null)
            {
                _form.SetStatusText("Dashboard not bound: ShellForm exposes no dashboard.");
                return;
            }

            _dashboard = page;
            if (_services.Dashboard != null)
            {
                _dashboard.DataSource = _services.Dashboard;
            }
            _dashboard.FavoriteGameClicked += OnFavoriteGameClicked;
            _dashboard.FavoriteModClicked += OnFavoriteModClicked;
            _dashboard.AnnouncementDismissed += (s, e) => SaveSettings();
            _dashboard.LinkClicked += (s, e) => OpenWebLinkInBrowser(e.LinkText);
            // The shell already routes _dashboard.StatusMessage to its status strip.
        }

        // ====================================================================================================
        // Page keys, nav
        // ====================================================================================================

        /// <summary>
        /// Value of ShellForm.ResolvePageKey (old platform choice for Game Mods and Homebrew, MW1-087 and MW1-088). On PS4 the
        /// Game Mods leaf shows the Homebrew page (old MainWindow Game Mods click, PS4 branch). Every other leaf is returned
        /// as is. The page's Platform is set first and the page reloads when the host shows it (OnPageShown).
        /// </summary>
        private string ResolvePageKey(string leafKey)
        {
            string pageKey = leafKey == ShellPageKeys.GameMods && CurrentPlatform() == Platform.PS4 ? ShellPageKeys.Homebrew : leafKey;
            LibraryPageBase page;
            if (pageKey != null && _library.TryGetValue(pageKey, out page))
            {
                page.Platform = CurrentLibraryPlatform();
            }
            return pageKey;
        }

        /// <summary>
        /// Shows only the nav leaves of the platform (old EnableConsoleActions and the start-up block of MainWindow_Load).
        /// PS3: Game Mods, Homebrew, Resources, Packages, Game Cheats. PS4: Homebrew, Games, and Game Mods only once a PS4
        /// is connected or its profile is selected (old MainWindow.cs 489 hides it at launch, 10269 shows it after connect).
        /// Xbox 360: Game Mods, Homebrew, Trainers. Unknown platform (no profile): everything except Custom Mods. PS4 Game
        /// Mods routes to Homebrew (see ResolvePageKey). Custom Mods is hidden in a Release build unless the owner option is
        /// set (old EnableConsoleActions, MainWindow.cs 10268, inside #if !DEBUG; see CustomModsNavRule). Game Saves and the
        /// General group stay visible.
        /// </summary>
        private void ApplyNavigationForPlatform(Platform? platform)
        {
            bool all = !platform.HasValue;
            bool ps3 = platform == Platform.PS3;
            bool ps4 = platform == Platform.PS4;
            bool xbox = platform == Platform.XBOX360;

            SetLeafVisible(ShellPageKeys.CustomMods, CustomModsLeafVisible());
            SetLeafVisible(ShellPageKeys.GameMods, !ps4 || _consoleEngaged);
            SetLeafVisible(ShellPageKeys.Homebrew, true);
            SetLeafVisible(ShellPageKeys.Trainers, all || xbox);
            SetLeafVisible(ShellPageKeys.Resources, all || ps3);
            SetLeafVisible(ShellPageKeys.PkgStore, all || ps3);
            SetLeafVisible(ShellPageKeys.Games, all || ps4);
            SetLeafVisible(ShellPageKeys.GameCheats, all || ps3);

            // If the visible page just became hidden, go home.
            string active = _form.Pages.ActiveKey;
            if (active != null && _form.Navigation.HasLeaf(active) && IsHiddenLeaf(active, all, ps3, ps4, xbox, _consoleEngaged))
            {
                _form.ShowPage(ShellPageKeys.Dashboard);
            }
        }

        /// <summary>
        /// True when the Custom Mods leaf is shown: always in a Debug build, and in a Release build only when the owner option
        /// is set (CustomModsNavRule). Old MainWindow.cs 10268 hid it inside #if !DEBUG.
        /// </summary>
        private static bool CustomModsLeafVisible()
        {
            return CustomModsNavRule.IsVisible(IsDebugBuild(), CustomModsNavRule.OwnerShowInRelease);
        }

        private static bool IsDebugBuild()
        {
#if DEBUG
            return true;
#else
            return false;
#endif
        }

        private static bool IsHiddenLeaf(string key, bool all, bool ps3, bool ps4, bool xbox, bool consoleEngaged)
        {
            if (key == ShellPageKeys.CustomMods)
            {
                return !CustomModsLeafVisible();
            }
            if (all)
            {
                return false;
            }
            switch (key)
            {
                case ShellPageKeys.GameMods: return ps4 && !consoleEngaged;
                case ShellPageKeys.Trainers: return !xbox;
                case ShellPageKeys.Resources: return !ps3;
                case ShellPageKeys.PkgStore: return !ps3;
                case ShellPageKeys.Games: return !ps4;
                case ShellPageKeys.GameCheats: return !ps3;
                default: return false;
            }
        }

        private void SetLeafVisible(string leafKey, bool visible)
        {
            _form.Navigation.SetLeafVisible(leafKey, visible);
        }

        private void SetLeafCaption(string leafKey, string resourceKey)
        {
            string text = _services.Localizer == null ? null : _services.Localizer(resourceKey);
            if (!string.IsNullOrEmpty(text))
            {
                _form.Navigation.SetLeafCaption(leafKey, text);
            }
        }

        private void SetGroupCaption(string groupKey, string resourceKey)
        {
            string text = _services.Localizer == null ? null : _services.Localizer(resourceKey);
            if (!string.IsNullOrEmpty(text))
            {
                _form.Navigation.SetGroupCaption(groupKey, text);
            }
        }

        // ====================================================================================================
        // Platform and connection state
        // ====================================================================================================

        private Platform? CurrentPlatform()
        {
            ConsoleProfile profile = _connection.IsConnected ? _connection.Profile : null;
            if (profile == null)
            {
                profile = EffectiveProfile();
            }
            return profile == null ? (Platform?)null : profile.Platform;
        }

        private LibraryPlatform CurrentLibraryPlatform()
        {
            Platform? platform = CurrentPlatform();
            if (platform == Platform.PS4)
            {
                return LibraryPlatform.PS4;
            }
            if (platform == Platform.XBOX360)
            {
                return LibraryPlatform.Xbox360;
            }
            return LibraryPlatform.PS3;
        }

        private static DashboardPlatform? ToDashboardPlatform(Platform? platform)
        {
            if (!platform.HasValue)
            {
                return null;
            }
            switch (platform.Value)
            {
                case Platform.PS4: return DashboardPlatform.PS4;
                case Platform.XBOX360: return DashboardPlatform.Xbox360;
                default: return DashboardPlatform.PS3;
            }
        }

        /// <summary>
        /// Pushes the connection and platform into the status strip, the ribbon, the nav, the pages and the dashboard.
        /// announce: put "Connected to ..." or "Disconnected" in the status text.
        /// </summary>
        private void ApplyConnectionState(bool announce)
        {
            bool connected = _connection.IsConnected;
            Platform? platform = CurrentPlatform();
            if (connected)
            {
                _consoleEngaged = true;
            }

            // Old StatusLabelHeaderIsConnected captions (CONNECTED / NOT_CONNECTED, MainWindow.cs:10411-10416), localised.
            // Old SetStatusConsole (MainWindow.cs:10378-10383) set the application button to the profile name when a profile was
            // chosen (startup, Change Profile, connect). It was not cleared on disconnect, so the name stays.
            ConsoleProfile shownProfile = EffectiveProfile();
            _form.SetProfileName(shownProfile == null ? string.Empty : shownProfile.Name);
            _form.SetConnectionLabels(
                PageUi.Text(_services.Localizer, "CONNECTED", "Connected"),
                PageUi.Text(_services.Localizer, "NOT_CONNECTED", "Not Connected"));
            _form.SetConsoleState(platform, connected, connected && _connection.WebManInstalled);
            _form.SetCurrentGame(_connection.CurrentGameName);
            _form.SetCurrentGameVisible(connected && AppHost.Settings.AlwaysShowCurrentGamePlaying);

            ApplyNavigationForPlatform(platform);

            LibraryPlatform libraryPlatform = CurrentLibraryPlatform();
            foreach (LibraryPageBase page in _library.Values)
            {
                page.Platform = libraryPlatform;
            }
            if (_dashboard != null)
            {
                _dashboard.Platform = ToDashboardPlatform(platform);
            }

            _fileManagerPage.ConsoleService = connected ? _connection.FileService : null;
            _fileManagerPage.InitialLocalPath = LocalPathFor(platform);
            _fileManagerPage.ConnectionChanged();

            if (announce)
            {
                ConsoleProfile profile = _connection.Profile;
                _form.SetStatusText(connected
                    ? "Connected to " + (profile == null ? "console" : profile.Name) + "."
                    : "Disconnected.");
            }
            ReloadActivePage();
        }

        private void ApplySettingsToPages()
        {
            SettingsData settings = AppHost.Settings;
            _downloadsPage.UseRelativeTimes = settings.UseRelativeTimes;
            _downloadsPage.DownloadsFolder = DownloadsFolder();
            _installedPage.UseRelativeTimes = settings.UseRelativeTimes;
            _fileManagerPage.UseFormattedFileSizes = settings.UseFormattedFileSizes;
            _fileManagerPage.UseRelativeTimes = settings.UseRelativeTimes;
            _fileManagerPage.AutoLoadDirectoryListings = settings.AutoLoadDirectoryListings;
            foreach (LibraryPageBase page in _library.Values)
            {
                page.UseRelativeTimes = settings.UseRelativeTimes;
                page.UseFormattedFileSizes = settings.UseFormattedFileSizes;
            }
            if (_dashboard != null)
            {
                _dashboard.UseRelativeTimes = settings.UseRelativeTimes;
            }
        }

        private static string DownloadsFolder()
        {
            return AppHost.Settings.PathDownloads.GetFullPath(AppHost.Settings.PathAppData);
        }

        private static string LocalPathFor(Platform? platform)
        {
            SettingsData s = AppHost.Settings;
            if (platform == Platform.PS4) { return s.LocalPathPS4; }
            if (platform == Platform.XBOX360) { return s.LocalPathXbox; }
            return s.LocalPathPS3;
        }

        /// <summary>Checks on the two ribbon check items follow the settings (old ToggleSettings... handlers set ButtonInstallModsToUSB.Checked).</summary>
        private void SyncRibbonChecks()
        {
            _form.Ribbon.SetChecked(RibbonCommandIds.DiscordPresence, AppHost.Settings.AlwaysShowPresence);
            _form.Ribbon.SetChecked(RibbonCommandIds.InstallModsToUsb, AppHost.Settings.InstallGameModsToUsbDevice);
        }

        // ====================================================================================================
        // Events: AppHost, connection, form lifecycle
        // ====================================================================================================

        private void OnAppStatusChanged(object sender, StatusEventArgs e)
        {
            string text = e.Status;
            Post(delegate { _form.SetStatusText(text); });

            // Old MainWindow.cs:10476-10508 SetStatus: a status with an exception (not the idle text) shows the ERROR_OCCURRED box
            // with the message, title ERROR, Error icon. MW3-152. The old report-issue prompt is commented out there and stays so.
            // The connect flow shows its own failure box (CONNECTION_FAILED); the connect-time status is not repeated in a second box.
            if (e.Exception != null && !_connectFlowBusy && text != PageUi.Text(_services.Localizer, "STATUS_IDLING", "Idling..."))
            {
                string message = e.Exception.Message;
                Post(delegate
                {
                    ArisenStudio.Forms.Tools.ToolFormSupport.ShowError(_form,
                        PageUi.Text(_services.Localizer, "ERROR", "Error"),
                        string.Format(PageUi.Text(_services.Localizer, "ERROR_OCCURRED", "An error occurred: {0}"), message));
                });
            }
        }

        private void OnUpdateAvailableChanged(bool available)
        {
            Post(delegate { _form.SetUpdateAvailable(available); });
        }

        private void OnConnectionChanged(object sender, EventArgs e)
        {
            Post(delegate { ApplyConnectionState(true); });
        }

        // Old MainWindow.cs:199 restored the saved window state when the window loaded. The port restores it on the first
        // Shown event, so the window may first appear at its default size (not verified: needs a desktop, D-99).
        // Normal mode only: smoke and page-capture runs keep the size set by PageCaptureRunner and Program.
        private void RestoreWindowState()
        {
            if (!_services.ManageWindowState)
            {
                return;
            }

            Screen[] screens = Screen.AllScreens;
            System.Drawing.Rectangle[] areas = new System.Drawing.Rectangle[screens.Length];
            for (int i = 0; i < screens.Length; i++)
            {
                areas[i] = screens[i].WorkingArea;
            }

            FormWindowState? saved = AppHost.Settings == null ? (FormWindowState?)null : AppHost.Settings.WindowState;
            WindowRestoreDecision decision = WindowStatePolicy.Decide(saved, null, areas);
            if (decision.Bounds.HasValue)
            {
                _form.Bounds = decision.Bounds.Value;
            }
            if (decision.State == FormWindowState.Maximized)
            {
                _form.WindowState = FormWindowState.Maximized;
            }
        }

        private async void OnFormShown(object sender, EventArgs e)
        {
            try
            {
                // Old MainWindow.cs:199: the saved window state is applied first (normal mode only). It has its own try, so a
                // failure here cannot skip the first-run wizard or the start-up below (deviation from the draft, see README).
                try
                {
                    RestoreWindowState();
                }
                catch (Exception ex)
                {
                    AppHost.SetStatus("Window state not restored: " + ex.Message, ex);
                }

                // Old first run: the setup wizard when there is no profile yet. The old app showed it only after the online load
                // (MainWindow.cs:228, 387-426). Q-117 owner ruling: it also runs offline, because local console setup works offline.
                if (_services.RunSetupWizardOnFirstUse && AppHost.Settings.FirstTimeUse && AppHost.Settings.ConsoleProfiles.Count == 0)
                {
                    DialogLauncher.ShowSetupWizard(_form, _dialogs, null);
                    AppHost.Settings.FirstTimeUse = false;
                    SaveSettings();
                    ApplyConnectionState(false);
                }
                else if (_services.RunSetupWizardOnFirstUse && AppHost.Settings.ConsoleProfiles.Count == 0)
                {
                    // Old MainWindow.cs:425-427: a later start with no profile at all shows the setup wizard again (MW1-015).
                    DialogLauncher.ShowSetupWizard(_form, _dialogs, null);
                    ApplyConnectionState(false);
                }

                // Old SetConsoleProfile (MainWindow.cs:522-553): the start-up default-profile rule. No profile: the new-profile
                // window with the default flag (create-default-if-null); the saved default is then the one profile. No default
                // profile while profiles exist: a must-have-default message, then the connections dialog. MW1-022.
                if (_services.RunSetupWizardOnFirstUse && AppHost.Settings.ConsoleProfiles.Count > 0 && AppHost.Settings.GetDefaultProfile() == null)
                {
                    ArisenStudio.Forms.Tools.ToolFormSupport.ShowWarning(_form,
                        PageUi.Text(_services.Localizer, "LABEL_DEFAULT_CONSOLE", "Default Console"),
                        PageUi.Text(_services.Localizer, "MUST_HAVE_DEFAULT_CONSOLE", "You must have at least one profile set as your default."));
                    DialogLauncher.ShowEditConnections(_form, _dialogs, true);
                    ApplyConnectionState(false);
                }

                if (_services.StartupAsync != null)
                {
                    _form.SetStatusText("Initializing...");
                    // Old MainWindow.cs:201 and :469: a busy overlay covers the window while start-up loads, input is disabled, and it
                    // is removed when start-up finishes (ShowSplashScreenProgress / CloseSplashScreenProgress). MW1-002, MW1-003.
                    LoadingOverlay overlay = LoadingOverlay.Show(_form);
                    try
                    {
                        await _services.StartupAsync();
                    }
                    finally
                    {
                        overlay.Close();
                    }
                    if (_form.IsDisposed)
                    {
                        return;
                    }
                    if (_dashboard != null)
                    {
                        _dashboard.ReloadAll();
                    }
                    ReloadActivePage();
                    _form.SetStatusText("Idling...");
                }

                _form.SetUpdateAvailable(UpdateExtensions.IsUpdateAvailable);

                // Old SetAboutInfo (MainWindow.cs about page): "version (date of the newest release)". MW3-137.
                DateTime? newestRelease = null;
                var releases = UpdateExtensions.AllReleases;
                if (releases != null && releases.Count > 0)
                {
                    newestRelease = releases[0].PublishedAt.DateTime;
                }
                _form.About.SetVersion(UpdateExtensions.CurrentVersionName, newestRelease);
            }
            catch (Exception ex)
            {
                AppHost.SetStatus("Start-up failed: " + ex.Message, ex);
            }
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (e.Cancel)
            {
                return;
            }

            try
            {
                if (_services.ManageWindowState)
                {
                    // Old MainWindow.cs:248-255: Normal or Minimized saves Normal, Maximized saves Maximized.
                    AppHost.Settings.WindowState = WindowStatePolicy.StateToSave(_form.WindowState);
                }

                SaveSettings();

                // Old MainWindow.cs:259-270: the Discord client is cleared, deinitialised and disposed after the settings save and
                // before the console disconnect (MW1-009). This build has no Discord client (DiscordAvailable is false, decision D5), so
                // the slot is kept and nothing runs. A host that starts presence sets ShellServices.ShuttingDown to stop it.
                if (_services.ShuttingDown != null)
                {
                    _services.ShuttingDown();
                }

                if (_connection.IsConnected)
                {
                    try
                    {
                        _connection.Disconnect();
                    }
                    catch (Exception ex)
                    {
                        AppHost.SetStatus("Disconnect failed: " + ex.Message, ex);
                    }
                }

                if (CacheClearAllowed && AppHost.Settings.ClearCacheOnClose)
                {
                    try
                    {
                        IoExtensions.DeleteDirectory(CacheFolder());
                    }
                    catch (Exception ex)
                    {
                        AppHost.SetStatus("Could not clear the cache: " + ex.Message, ex);
                    }
                }

            }
            catch (Exception ex)
            {
                AppHost.SetStatus("Close handler failed: " + ex.Message, ex);
            }
        }

        private void OnFormClosed(object sender, FormClosedEventArgs e)
        {
            Detach();
        }

        /// <summary>Removes every subscription. Called when the form closes; safe to call twice.</summary>
        public void Detach()
        {
            if (!_attached)
            {
                return;
            }
            _attached = false;
            AppHost.StatusChanged -= OnAppStatusChanged;
            AppHost.UpdateAvailableChanged -= OnUpdateAvailableChanged;
            _connection.Changed -= OnConnectionChanged;
            _form.RibbonCommandRequested -= OnRibbonCommandRequested;
            _form.Shown -= OnFormShown;
            _form.FormClosing -= OnFormClosing;
            _form.FormClosed -= OnFormClosed;
            _form.ResolvePageKey = null;
        }

        // ====================================================================================================
        // Ribbon commands
        // ====================================================================================================

        private void OnRibbonCommandRequested(object sender, RibbonCommandEventArgs e)
        {
            RunSafe(HandleRibbonAsync(e));
        }

        private async Task HandleRibbonAsync(RibbonCommandEventArgs e)
        {
            string id = e.CommandId;

            // Check commands: the shell already showed the Settings page; write the setting the check stands for.
            if (id == RibbonCommandIds.DiscordPresence)
            {
                // Old MainWindow.cs:717-730: the check selects the Discord tab of the Settings page.
                _settingsPage?.SelectTab("discord");
                if (!_services.DiscordAvailable)
                {
                    // This build has no Discord client: put the check back on the saved value, change nothing.
                    SyncRibbonChecks();
                    return;
                }

                AppHost.Settings.AlwaysShowPresence = e.Checked;
                AfterSettingWrite(true);
                return;
            }
            if (id == RibbonCommandIds.InstallModsToUsb)
            {
                // Old MainWindow.cs:717-730: the check selects the Mods tab of the Settings page.
                _settingsPage?.SelectTab("mods");
                AppHost.Settings.InstallGameModsToUsbDevice = e.Checked;
                AfterSettingWrite(false);
                return;
            }

            switch (id)
            {
                case RibbonCommandIds.HeaderUpdate:
                    await RunUpdateFlowAsync(false);
                    return;

                case RibbonCommandIds.CheckForUpdates:
                    await RunUpdateFlowAsync(true);
                    return;

                case RibbonCommandIds.ConnectConsole:
                    await ConnectFlowAsync();
                    return;

                case RibbonCommandIds.DisconnectConsole:
                    DisconnectFlow();
                    return;

                case RibbonCommandIds.AddNewProfile:
                    AddNewProfile();
                    return;

                case RibbonCommandIds.EditProfiles:
                    DialogLauncher.ShowEditConnections(_form, _dialogs, true);
                    ApplyConnectionState(false);
                    return;

                case RibbonCommandIds.ChangeProfile:
                    ChangeProfile();
                    return;

                case RibbonCommandIds.SetupWizard:
                    // Old ButtonSetupWizard_ItemClick (MainWindow.cs:696-699) opened the wizard from app state.
                    // Route through the launcher so profile, language and Xbox scan are passed in (ribbon-gap-commands gap 1).
                    DialogLauncher.ShowSetupWizard(_form, _dialogs, null);
                    ApplyConnectionState(false);
                    return;

                case RibbonCommandIds.ScanXboxConsoles:
                    // Cross-area (granted, GRANT 7): the old command scanned and added the profiles itself (MainWindow.cs:658-681).
                    // It used to open the Setup Wizard (an assumption, ledger F-4).
                    ScanXboxConsoles();
                    return;

                case RibbonCommandIds.DownloadsFolder:
                    PickDownloadsFolder();
                    return;

                case RibbonCommandIds.ToolsPsVirtualController:
                    OpenVirtualController();
                    return;

                case RibbonCommandIds.ToolsPsGamesMountBd:
                    await MountGameAsync(e, "BD", new string[] { ArisenStudio.Services.ConsolePaths.GamesBd, ArisenStudio.Services.ConsolePaths.GamesBdAlt }, true);
                    return;

                case RibbonCommandIds.ToolsPsGamesMountIso:
                    await MountGameAsync(e, "ISO", new string[] { ArisenStudio.Services.ConsolePaths.GamesIso }, false);
                    return;

                case RibbonCommandIds.ToolsPsGamesMountPsn:
                    await MountGameAsync(e, "PSN", new string[] { ArisenStudio.Services.ConsolePaths.GamesPsn }, true);
                    return;
            }

            // The webMAN Game Launcher reports its status (old ButtonToolsPsGamesOpenGUI_ItemClick, MainWindow.cs:895-901).
            // The other Tools openers set no status in the old app.
            bool openGui = id == RibbonCommandIds.ToolsPsGamesOpenGui;
            if (openGui)
            {
                _form.SetStatusText("webMAN Commands - Opening Game Launcher...");
            }

            if (DialogLauncher.TryShowTool(_form, _dialogs, id))
            {
                if (openGui)
                {
                    _form.SetStatusText("webMAN Commands - Successfully Opened Game Launcher.");
                }

                // Tools can change settings (regions, game files) and the installed state.
                SaveSettings();
                return;
            }

            // webMAN and XBDM commands go to the connection. The two notify commands ask for the text first.
            if (IsConsoleCommand(id))
            {
                string argument = null;
                if (id == RibbonCommandIds.ToolsPsNotifyMessage || id == RibbonCommandIds.ToolsXboxNotifyMessage)
                {
                    argument = TextPromptForm.Show(_form, e.Caption, "Message:", string.Empty);
                    // Old MainWindow.cs:1005-1010 ButtonToolsPsNotifyMessage_ItemClick: a blank entry sets "No message was entered.
                    // Cancelled." and stops. The old code then fell through to a second block and sent an empty popup (a
                    // bug, not reproduced here: deviation DEV-notify-empty-b1, MW1-069).
                    if (string.IsNullOrWhiteSpace(argument))
                    {
                        _form.SetStatusText("No message was entered. Cancelled.");
                        return;
                    }
                }
                // webMAN power, launch and unmount show the old busy text first (old MainWindow.cs:855-1002). Other ids are unchanged.
                string webManKind = ArisenStudio.Services.Extra.StatusTextsRibbon.WebManKindFor(id);
                if (webManKind != null)
                {
                    _form.SetStatusText(ArisenStudio.Services.Extra.StatusTexts.WebManBusy(webManKind));
                }
                bool ok = await _connection.RunCommandAsync(id, argument);
                string doneText = webManKind != null
                    ? ArisenStudio.Services.Extra.StatusTexts.WebManDone(webManKind)
                    : e.Caption + ": done.";
                _form.SetStatusText(ok ? doneText : e.Caption + ": not available.");
                // The old power handlers called DisconnectConsole() after the command. Only on success.
                if (ok && IsPowerCommand(id))
                {
                    _connection.Disconnect();
                }
                return;
            }

            _form.SetStatusText(e.Caption + ": not available yet.");
        }

        // Old ButtonToolsPsGamesMountBD/ISO/PSN_ItemClick: list the games on the console, pick one, then mount it through
        // the connection. Lists through IConsoleFileService, which has no FTP client; with no connection it reports
        // "not available" and makes no call.
        private async Task MountGameAsync(RibbonCommandEventArgs e, string kind, string[] libraries, bool wantFolders)
        {
            IConsoleFileService service = _connection.FileService;
            if (!_connection.IsConnected || service == null)
            {
                _form.SetStatusText(e.Caption + ": not available.");
                return;
            }

            _form.SetStatusText("Fetching games (" + kind + ") list...");

            List<ListItem> games = new List<ListItem>();
            foreach (string root in ArisenStudio.Services.ConsolePaths.DeviceRoots(AppHost.Settings.ShowGamesFromExternalDevices))
            {
                foreach (string folder in libraries)
                {
                    string library = ArisenStudio.Services.ConsolePaths.Library(root, folder);
                    if (!await service.ExistsAsync(library.TrimEnd('/'), true))
                    {
                        continue;
                    }

                    foreach (FileManagerEntry entry in await service.ListAsync(library))
                    {
                        if (entry.IsDirectory == wantFolders)
                        {
                            games.Add(new ListItem { Name = entry.Name, Value = library + entry.Name });
                        }
                    }
                }
            }

            if (games.Count == 0)
            {
                _form.SetStatusText("webMAN Commands - No Games (" + kind + ") Found.");
                ArisenStudio.Forms.Tools.ToolFormSupport.ShowWarning(_form, "No Games Found", "No games (" + kind + ") can be found on your console. If you have them on external devices then enable this option in your settings.");
                return;
            }

            ListItem selected = ArisenStudio.Forms.Tools.ToolFormSupport.PickFromList(_form, "Games List (" + kind + ")", games);
            if (selected == null)
            {
                _form.SetStatusText("webMAN Commands - Mount Game (" + kind + ") Cancelled.");
                return;
            }

            _form.SetStatusText("webMAN Commands - Mounting Game (" + kind + "): " + selected.Name);
            bool ok = await _connection.RunCommandAsync(e.CommandId, selected.Value);
            _form.SetStatusText(ok ? "webMAN Commands - Successfully Mounted Game (" + kind + "): " + selected.Name : e.Caption + ": not available.");
        }

        // Old ButtonToolsPsVirtualController_ItemClick (MainWindow.cs:1021-1026): opens one fixed page in the browser.
        // The ribbon group is enabled only for a connected PS3 (RibbonBar.ApplyConsoleState). It is not a webMAN call, so it
        // does not go through IConsoleConnection.RunCommandAsync.
        private void OpenVirtualController()
        {
            _form.SetStatusText("webMAN Commands - Virtual Controller: Opening in Web Browser");
            bool enabled = VirtualControllerLink.IsEnabled(_connection.IsConnected, CurrentPlatform() == Platform.PS3);
            bool opened = enabled && BrowserLaunchAllowed && VirtualControllerLink.Open();
            _form.SetStatusText(opened
                ? "webMAN Commands - Virtual Controller: Opened in Web Browser"
                : "webMAN Commands - Virtual Controller: not available.");
        }

        private static bool IsPowerCommand(string id)
        {
            switch (id)
            {
                case RibbonCommandIds.ToolsPsPowerShutdown:
                case RibbonCommandIds.ToolsPsPowerRestart:
                case RibbonCommandIds.ToolsPsPowerSoftReboot:
                case RibbonCommandIds.ToolsPsPowerHardReboot:
                case RibbonCommandIds.ToolsPsPowerQuickReboot:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Old MainWindow.cs:658-681 (ButtonScanXboxConsoles_ItemClick): scans for Xbox consoles, adds each profile to the
        /// saved connections, and shows the count. The scanner is hardware-only (XDevkit discovery); in this build
        /// IConsoleConnection.ScanXboxConsoles finds nothing: the status text of D-70 is shown, no box. UNVERIFIED (needs hardware).
        /// </summary>
        private void ScanXboxConsoles()
        {
            _form.SetStatusText(PageUi.Text(_services.Localizer, "SCANNING_XBOX_CONSOLES", "Scanning for Xbox consoles..."));

            try
            {
                int count = 0;
                IConsoleConnection connection = _connection;

                if (connection != null)
                {
                    foreach (ConsoleProfile profile in connection.ScanXboxConsoles())
                    {
                        AppHost.Settings.ConsoleProfiles.Add(profile);
                        count++;
                    }
                }

                if (count > 0)
                {
                    SaveSettings();
                }

                if (count > 0)
                {
                    ArisenStudio.Forms.Tools.ToolFormSupport.ShowInfo(_form, PageUi.Text(_services.Localizer, "XBOX_CONSOLES", "Xbox Consoles"),
                        "A total of " + count + " console profiles were added to your connections.");
                }
                else
                {
                    // Settled D-70 / Q-029: with no scanner in this build (and nothing found) the honest result is the unavailable status,
                    // not a success box that says 0 profiles were added.
                    _form.SetStatusText("Xbox console scan is not available in this build.");
                    return;
                }
            }
            catch (Exception ex)
            {
                ArisenStudio.Forms.Tools.ToolFormSupport.LogError(ex, "Unable to scan for Xbox consoles.");
                ArisenStudio.Forms.Tools.ToolFormSupport.ShowError(_form, PageUi.Text(_services.Localizer, "XBOX_CONSOLES", "Xbox Consoles"),
                    "Unable to scan for Xbox consoles.\n\nError: " + ex.Message);
            }

            _form.SetStatusText(PageUi.Text(_services.Localizer, "SCANNING_XBOX_FINISHED", "Finished scanning for Xbox consoles."));
        }

        private static bool IsConsoleCommand(string id)
        {
            switch (id)
            {
                case RibbonCommandIds.ToolsPsPowerShutdown:
                case RibbonCommandIds.ToolsPsPowerRestart:
                case RibbonCommandIds.ToolsPsPowerSoftReboot:
                case RibbonCommandIds.ToolsPsPowerHardReboot:
                case RibbonCommandIds.ToolsPsPowerQuickReboot:
                case RibbonCommandIds.ToolsPsGamesMountBd:
                case RibbonCommandIds.ToolsPsGamesMountIso:
                case RibbonCommandIds.ToolsPsGamesMountPsn:
                case RibbonCommandIds.ToolsPsGamesUnmount:
                case RibbonCommandIds.ToolsPsGamesLaunchGame:
                case RibbonCommandIds.ToolsPsNotifyMessage:
                case RibbonCommandIds.ToolsXboxPowerShutdown:
                case RibbonCommandIds.ToolsXboxPowerSoftReboot:
                case RibbonCommandIds.ToolsXboxPowerHardReboot:
                case RibbonCommandIds.ToolsXboxNotifyMessage:
                    return true;
                default:
                    return false;
            }
        }

        private void AfterSettingWrite(bool discord)
        {
            SaveSettings();
            _settingsPage.LoadSettings();
            SyncRibbonChecks();
            if (discord && _services.DiscordSettingsChanged != null)
            {
                _services.DiscordSettingsChanged();
            }
        }

        // A second Connect click while a connect flow is open does nothing (the first flow reports its result).
        private bool _connectFlowBusy;

        // Counts disconnects. A connect that fails because a disconnect ran during it shows no failure box.
        private int _connectAttempt;

        private async Task RunUpdateFlowAsync(bool forceRefresh)
        {
            ModDeckReleaseInfo release = forceRefresh ? null : ModDeckUpdater.LatestRelease;
            if (release == null)
            {
                _form.SetStatusText("Checking for ModDeck updates...");
                ModDeckUpdateCheckResult check = await ModDeckUpdater.CheckForUpdateAsync(
                    UpdateExtensions.CurrentVersion.ToString(),
                    System.Threading.CancellationToken.None);

                if (_form == null || _form.IsDisposed)
                {
                    return;
                }

                if (!string.IsNullOrEmpty(check.Error))
                {
                    _form.SetStatusText(check.Error);
                    if (forceRefresh)
                    {
                        MessageBox.Show(_form, check.Error, "ModDeck Update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    else
                    {
                        OpenWebLinkInBrowser(Urls.ModDeckReleasesPage);
                    }
                    return;
                }

                if (!check.UpdateAvailable || check.Release == null)
                {
                    UpdateExtensions.IsUpdateAvailable = false;
                    AppHost.UpdateAvailable(false);
                    string upToDate = "ModDeck is up to date (" + UpdateExtensions.CurrentVersionName + ").";
                    _form.SetStatusText(upToDate);
                    MessageBox.Show(_form, upToDate, "ModDeck Update", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                release = check.Release;
                UpdateExtensions.IsUpdateAvailable = true;
                AppHost.UpdateAvailable(true);
            }

            _form.SetStatusText("ModDeck " + (release.TagName ?? ("v" + release.Version)) + " is available.");
            bool restart = false;
            using (UpdateDialog dialog = new UpdateDialog(release, OpenWebLinkInBrowser))
            {
                _ = dialog.ShowDialog(_form);
                restart = dialog.RestartRequested;
            }

            if (restart && _form != null && !_form.IsDisposed)
            {
                _form.Close();
            }
        }

        private async Task ConnectFlowAsync()
        {
            if (_connectFlowBusy)
            {
                return;
            }

            _connectFlowBusy = true;
            try
            {
                await ConnectFlowCoreAsync();
            }
            finally
            {
                _connectFlowBusy = false;
            }
        }

        private async Task ConnectFlowCoreAsync()
        {
            ConsoleProfile profile;

            if (_connection.IsConnected && _connection.Profile != null)
            {
                // Caption "Reconnect Console": same profile again.
                profile = _connection.Profile;
                _connection.Disconnect();
            }
            else
            {
                if (AppHost.Settings.ConsoleProfiles.Count == 0)
                {
                    DialogLauncher.ShowSetupWizard(_form, _dialogs, null);
                    ApplyConnectionState(false);
                    if (AppHost.Settings.ConsoleProfiles.Count == 0)
                    {
                        return;
                    }
                }
                // Old ButtonConnectConsole_ItemClick (MainWindow.cs:601-615) connected to the current profile (the default, or the
                // one picked with Change Profile) without asking. The picker shows only when there is no current profile.
                profile = EffectiveProfile();
                if (profile == null)
                {
                    profile = DialogLauncher.ShowConnections(_form, _dialogs, null);
                }
                if (profile == null)
                {
                    return;
                }
            }

            // Old MainWindow.cs:1096: CONNECTING_TO_CONSOLE ("Connecting to: {0}") formatted with "Name (Address)".
            _form.SetStatusText(ArisenStudio.Services.Extra.StatusTexts.ConnectingTo(PageUi.Text(_services.Localizer, "CONNECTING_TO_CONSOLE", "Connecting to: {0}"), profile.Name, profile.Address));
            // A failed connect is reported by the connection itself through AppHost.SetStatus ("Unable to connect to console."
            // for PS4, old UNABLE_TO_CONNECT). Nothing is written here on failure, so that text is not replaced.
            int attempt = _connectAttempt;
            bool connected = await _connection.ConnectAsync(profile);
            // A successful connect raises IConsoleConnection.Changed, which runs ApplyConnectionState.
            if (connected)
            {
                // Old MainWindow.cs:1243-1249 (release builds): the success status line, then the success box.
                string successText = PageUi.Text(_services.Localizer, "SUCCESS_CONNECTED", "Successfully connected to console.");
                _form.SetStatusText(ArisenStudio.Services.Extra.StatusTexts.ConnectSucceeded(successText));
                ArisenStudio.Forms.Tools.ToolFormSupport.ShowInfo(_form, PageUi.Text(_services.Localizer, "SUCCESS", "Success"), successText);

                // Old MainWindow.cs:1251-1260: after the success box, with Settings.AutoLoadDirectoryListings on (or the file
                // manager open) the file manager starts. The page does this through its first-show path (OnPageShown): the console
                // folder is listed on a ticket, so a disconnect cancels it. Skipped when the page is already active, because
                // ApplyConnectionState has just reloaded it.
                if (AppHost.Settings.AutoLoadDirectoryListings && _connection.IsConnected && _form.Pages.ActiveKey != ShellPageKeys.FileManager)
                {
                    _fileManagerPage.OnPageShown();
                }
            }
            else if (attempt == _connectAttempt)
            {
                // Old MainWindow.cs:1270-1273: the connect-failure box (CONNECTION_FAILED, UNABLE_TO_CONNECT, Error icon). The
                // connection already set the status line. A disconnect during the connect is not a failure, so no box then.
                ArisenStudio.Forms.Tools.ToolFormSupport.ShowError(_form,
                    PageUi.Text(_services.Localizer, "CONNECTION_FAILED", "Connection Failed"),
                    PageUi.Text(_services.Localizer, "UNABLE_TO_CONNECT", "Unable to connect to console."));
            }
        }

        /// <summary>
        /// Disconnect with the old status and box (old MainWindow.cs:1289 and :1336-1337): the busy status, the disconnect, then
        /// the success status and the information box. The connection itself raises the state change.
        /// </summary>
        private void DisconnectFlow()
        {
            _connectAttempt++;
            _form.SetStatusText(ArisenStudio.Services.Extra.StatusTexts.Disconnecting(PageUi.Text(_services.Localizer, "DISCONNECTING_FROM_CONSOLE", "Disconnecting from console.")));
            _connection.Disconnect();
            string doneText = PageUi.Text(_services.Localizer, "SUCCESS_DISCONNECTED", "Successfully disconnected from console.");
            _form.SetStatusText(ArisenStudio.Services.Extra.StatusTexts.Disconnected(doneText));
            ArisenStudio.Forms.Tools.ToolFormSupport.ShowInfo(_form, PageUi.Text(_services.Localizer, "SUCCESS", "Success"), doneText);
        }

        private void AddNewProfile()
        {
            ConsoleProfile profile = DialogLauncher.ShowNewProfile(_form, _dialogs, null, false);
            if (profile == null)
            {
                return;
            }
            if (!AppHost.Settings.ConsoleProfiles.Contains(profile))
            {
                if (AppHost.Settings.ConsoleProfiles.Count == 0)
                {
                    profile.IsDefault = true;
                }
                AppHost.Settings.ConsoleProfiles.Add(profile);
            }
            SaveSettings();
            ApplyConnectionState(false);
        }

        /// <summary>
        /// Test seam for the --page-platform run (PageCaptureRunner only). Sets the same flag ChangeProfile and a connect set,
        /// then re-applies the navigation. It does not save settings and does not connect. UI thread only.
        /// </summary>
        internal void EngageConsoleForCapture()
        {
            _consoleEngaged = true;
            ApplyConnectionState(false);
        }

        // The profile chosen with Change Profile for this run only (D-175). Null until the user picks one.
        private ConsoleProfile _sessionProfile;

        /// <summary>The profile for this run: the one picked with Change Profile (while it still exists), else the saved default.</summary>
        private ConsoleProfile EffectiveProfile()
        {
            if (_sessionProfile != null && AppHost.Settings.ConsoleProfiles.Contains(_sessionProfile))
            {
                return _sessionProfile;
            }

            _sessionProfile = null;
            return AppHost.Settings.GetDefaultProfile();
        }

        private void ChangeProfile()
        {
            // Assumption: the old Change Profile picked the default profile (ConnectionsDialog without connecting).
            ConsoleProfile chosen = DialogLauncher.ShowConnections(_form, _dialogs, null);
            if (chosen == null)
            {
                return;
            }

            // Old MainWindow.cs:639-641: picking another profile while a console is connected disconnects it first.
            if (_connection.IsConnected && !ReferenceEquals(_connection.Profile, chosen))
            {
                DisconnectFlow();
            }
            // Settled D-175 / Q-029: Change Profile is for this run only (the old app never changed the saved default: old
            // MainWindow.cs:630-650). The saved default (IsDefault) is left alone, so the next launch opens the default profile.
            _sessionProfile = chosen;
            _consoleEngaged = true;
            ApplyConnectionState(false);
            _form.SetStatusText("Profile: " + chosen.Name + ".");
        }

        // Old MainWindow.ButtonDownloadsFolder_ItemClick (MainWindow.cs:701-715): a folder picker titled with the Downloads
        // label. A folder that does not exist shows DIRECTORY_NOT_EXIST and leaves the box alone; otherwise the picked folder
        // goes into the Downloads box on the Settings page. The old handler did not set Settings.PathDownloads.
        private void PickDownloadsFolder()
        {
            string picked;
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = PageUi.Text(_services.Localizer, "LABEL_DOWNLOADS", "Downloads");
                dialog.ShowNewFolderButton = true;
                picked = dialog.ShowDialog(_form) == DialogResult.OK ? dialog.SelectedPath : null;
            }

            FolderPickRules.PickOutcome outcome = FolderPickRules.Decide(picked, Directory.Exists);
            if (outcome == FolderPickRules.PickOutcome.Cancelled)
            {
                return;
            }
            if (outcome == FolderPickRules.PickOutcome.Missing)
            {
                ArisenStudio.Forms.Tools.ToolFormSupport.ShowWarning(_form,
                    PageUi.Text(_services.Localizer, "DIRECTORY_NOT_FOUND", "Directory Not Found"),
                    PageUi.Text(_services.Localizer, "DIRECTORY_NOT_EXIST", "This directory doesn't exist on your computer."));
                return;
            }
            _settingsPage.SetDownloadsPathText(picked);
        }

        // ====================================================================================================
        // Page events
        // ====================================================================================================

        private void OnPageStatus(object sender, PageStatusEventArgs e)
        {
            _form.SetStatusText(e.Message);
        }

        private void OnSettingChanged(object sender, SettingChangedEventArgs e)
        {
            SaveSettings();
            switch (e.Name)
            {
                case "UseRelativeTimes":
                case "UseFormattedFileSizes":
                case "AutoLoadDirectoryListings":
                    ApplySettingsToPages();
                    ReloadActivePage();
                    break;
                case "PathDownloads":
                case "PathAppData":
                    _downloadsPage.DownloadsFolder = DownloadsFolder();
                    break;
                case "AlwaysShowCurrentGamePlaying":
                    _form.SetCurrentGameVisible(_connection.IsConnected && AppHost.Settings.AlwaysShowCurrentGamePlaying);
                    break;
                case "InstallGameModsToUsbDevice":
                case "AlwaysShowPresence":
                case "ShowCurrentGamePlaying":
                    SyncRibbonChecks();
                    break;
            }
        }

        private void OnLanguageChanged(object sender, ItemEventArgs<string> e)
        {
            string previous = AppHost.Settings.Language;

            bool supported = true;
            if (_services.SwitchLanguage != null)
            {
                supported = _services.SwitchLanguage(e.Item);
            }
            if (!supported)
            {
                _settingsPage.SelectLanguage(previous);
                _form.SetStatusText("Language not supported: " + e.Item);
                // Old MainWindow.cs:4685-4687 and :4698-4700: the language-help box (LANGUAGE_NOT_SUPPORTED title, Asterisk icon).
                ArisenStudio.Forms.Tools.ToolFormSupport.ShowInfo(_form,
                    PageUi.Text(_services.Localizer, "LANGUAGE_NOT_SUPPORTED", "Language Not Supported"),
                    PageUi.Text(_services.Localizer, "LANGUAGE_HELP", "Sorry, but this language is currently not supported yet. If you would like to help us add this language, please join our Discord Server and let us know!"));
                return;
            }

            AppHost.Settings.Language = e.Item;
            if (_services.Language != null)
            {
                _dialogs.Language = _services.Language;
            }
            SaveSettings();
            ApplyLanguage();
        }

        private void OnDiscordSettingsChanged(object sender, EventArgs e)
        {
            SaveSettings();
            SyncRibbonChecks();
            if (_services.DiscordSettingsChanged != null)
            {
                _services.DiscordSettingsChanged();
            }
        }

        private void OnClearCacheRequested(object sender, EventArgs e)
        {
            if (!CacheClearAllowed) { return; }
            try
            {
                IoExtensions.DeleteDirectory(CacheFolder());
                // Old MainWindow.cs:5452-5455 called Application.Restart(). The port starts a new copy of the running program
                // (AppRelaunch) and then closes this window. UNVERIFIED on Mono: the relaunch has not been run.
                if (AppRelaunch.TryRelaunchCurrent(RestartAllowed, null))
                {
                    _form.Close();
                }
                else
                {
                    _form.SetStatusText("Restart is not available in this session. The cache was cleared.");
                }
            }
            catch (Exception ex)
            {
                _form.SetStatusText("Unable to clear local cache. Error: " + ex.Message);
            }
        }

        private static string CacheFolder()
        {
            return Path.Combine(UserFolders.AppData, "Cache");
        }

        private void OnLocalPathChanged(object sender, ItemEventArgs<string> e)
        {
            if (!AppHost.Settings.RememberLocalPath || string.IsNullOrWhiteSpace(e.Item))
            {
                return;
            }
            Platform? platform = CurrentPlatform();
            if (platform == Platform.PS4) { AppHost.Settings.LocalPathPS4 = e.Item; }
            else if (platform == Platform.XBOX360) { AppHost.Settings.LocalPathXbox = e.Item; }
            else { AppHost.Settings.LocalPathPS3 = e.Item; }
        }

        private void OnConsolePathChanged(object sender, ItemEventArgs<string> e)
        {
            if (!AppHost.Settings.RememberConsolePath || string.IsNullOrWhiteSpace(e.Item))
            {
                return;
            }
            Platform? platform = CurrentPlatform();
            if (platform == Platform.PS4) { AppHost.Settings.ConsolePathPS4 = e.Item; }
            else if (platform == Platform.XBOX360) { AppHost.Settings.ConsolePathXbox = e.Item; }
            else { AppHost.Settings.ConsolePathPS3 = e.Item; }
        }

        private void OnAddToModulesRequested(object sender, AddToModulesEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(e.Name))
            {
                e.Error = "The module name is empty.";
                return;
            }
            foreach (ListItem item in AppHost.Settings.GameFilesXbox)
            {
                if (string.Equals(item.Name, e.Name, StringComparison.OrdinalIgnoreCase))
                {
                    // Old MainWindow.cs:4285: FILE_NAME_EXISTS_IN_MODULES text (title FILE_NAME_DUPLICATE, Exclamation icon). The page
                    // shows the body with its own title for now; the title needs AddToModulesEventArgs support (Bonnard, FileManagerPage).
                    e.Error = PageUi.Text(_services.Localizer, "FILE_NAME_EXISTS_IN_MODULES", "You already have a module with this name.");
                    e.ErrorTitle = PageUi.Text(_services.Localizer, "FILE_NAME_DUPLICATE", "Duplicate Name");
                    return;
                }
            }
            AppHost.Settings.GameFilesXbox.Add(new ListItem { Name = e.Name, Value = e.Path });
            SaveSettings();
        }

        // ---- downloads and installed pages ----

        // Old MainWindow.cs:2079-2085. The page has already asked the question. Deletes every .zip under the downloads
        // folder, then clears the records. If any file could not be deleted, or the folder could not be listed, the
        // records are kept so the user can retry (open decision D2).
        private void OnDownloadsDeleteAll(object sender, EventArgs e)
        {
            DownloadsDeleteAllResult result = DownloadsDeleteAllPlanner.Execute(DownloadsFolder());
            if (result.ListError != null)
            {
                _form.SetStatusText("Could not list the downloads folder: " + result.ListError);
                _downloadsPage.Reload();
                return;
            }
            if (result.Failed.Count > 0)
            {
                _form.SetStatusText("Could not delete " + result.Failed.Count + " file(s). The download records were kept.");
                _downloadsPage.Reload();
                return;
            }
            if (AppHost.Settings.DownloadedMods != null)
            {
                AppHost.Settings.DownloadedMods.Clear();
            }
            SaveSettings();
            _downloadsPage.Reload();
            _form.SetStatusText("Deleted " + result.Deleted.Count + " download file(s).");
        }

        private void OnDownloadDetailsRequested(object sender, ItemEventArgs<DownloadRowInfo> e)
        {
            ModItemData mod = _services.Lookup == null ? null : _services.Lookup.FindDownloadedMod(e.Item);
            if (mod == null)
            {
                // PS4 downloads are homebrew apps (no mod library): the app's details dialog, as the old ShowDetails did.
                AppItemData downloadedApp = _services.Lookup == null ? null : _services.Lookup.FindDownloadedApp(e.Item);
                if (downloadedApp != null && DialogLauncher.ShowItemAppDetails(_form, _dialogs, downloadedApp))
                {
                    ReloadActivePage();
                    return;
                }
                _form.SetStatusText("Details not available for this download.");
                return;
            }
            DialogLauncher.ShowItemDetails(_form, _dialogs, _dialogs.Categories, mod);
            ReloadActivePage();
        }

        private void OnInstalledDetailsRequested(object sender, ItemEventArgs<InstalledRowInfo> e)
        {
            object item = _services.Lookup == null ? null : _services.Lookup.FindInstalledItem(e.Item);
            if (item == null || !OpenDetails(item))
            {
                _form.SetStatusText("Details not available for this item.");
            }
        }

        private void OnInstalledUninstallRequested(object sender, ItemEventArgs<InstalledRowInfo> e)
        {
            object item = _services.Lookup == null ? null : _services.Lookup.FindInstalledItem(e.Item);
            CustomItemData custom = item as CustomItemData;
            if (custom != null)
            {
                DialogLauncher.ShowTransferCustom(_form, _dialogs, TransferType.UninstallCustom, custom);
                ReloadActivePage();
                return;
            }
            // Old list Uninstall (MainWindow.cs:2543-2625): a PS3 or Xbox mod goes straight to UninstallMods, and a PS4 app to
            // UninstallApplication, without the details dialog. MW1-136. Needs the lookup (Lookup is wired by FullShellIntegration;
            // until then item is null and the status says so, as before).
            ModItemData mod = item as ModItemData;
            if (mod != null)
            {
                CategoryItem category = _dialogs.Categories == null ? null : mod.GetCategory(_dialogs.Categories);
                // The region the installed row recorded (old ShowTransferModsDialog gets the installed file's region).
                DialogLauncher.ShowTransferMod(_form, _dialogs, TransferType.UninstallMods, category, mod, null, e.Item.Region ?? string.Empty);
                ReloadActivePage();
                return;
            }

            AppItemData app = item as AppItemData;
            if (app != null)
            {
                CategoryItem appCategory = _dialogs.Categories == null ? null : app.GetCategory(_dialogs.Categories);
                DialogLauncher.ShowTransferApp(_form, _dialogs, TransferType.UninstallApplication, appCategory, app, null);
                ReloadActivePage();
                return;
            }

            if (item == null || !OpenDetails(item))
            {
                _form.SetStatusText("Uninstall not available for this item.");
            }
        }

        // ---- dashboard ----

        private void OnFavoriteGameClicked(object sender, FavoriteGameEventArgs e)
        {
            // Opens the page for the tile's platform, then keeps only the tile's category (ledger MW1-097). ShowPage reloads the
            // page first, so the category is chosen in the current filter list. PS4 favourites are homebrew categories.
            FavoriteTileRouting.Target target = FavoriteTileRouting.Resolve(e.Game.Platform, e.Game.CategoryTitle);
            _form.ShowPage(target.PageKey);
            LibraryPageBase page;
            if (target.CategoryTitle != null && _library.TryGetValue(target.PageKey, out page))
            {
                page.ShowCategory(target.CategoryTitle);
            }
        }

        private void OnFavoriteModClicked(object sender, FavoriteModEventArgs e)
        {
            ModItemData mod = _services.Lookup == null ? null : _services.Lookup.FindFavoriteMod(e.Mod);
            if (mod == null)
            {
                // PS4 favourites are homebrew apps. Old FavoriteModsItem_Click (MainWindow.cs:1755-1775) shows details for PS4 too.
                AppItemData favouriteApp = _services.Lookup == null ? null : _services.Lookup.FindFavoriteApp(e.Mod);
                if (favouriteApp != null && DialogLauncher.ShowItemAppDetails(_form, _dialogs, favouriteApp))
                {
                    SaveSettings();
                    return;
                }
                _form.SetStatusText("Details not available for " + e.Mod.ModName + ".");
                return;
            }
            DialogLauncher.ShowItemDetails(_form, _dialogs, _dialogs.Categories, mod);
            SaveSettings();
        }

        // ---- library pages ----

        /// <summary>
        /// Opens the details dialog for a row's Tag. The ILibraryDataSource must put the database object in LibraryRowInfo.Tag:
        /// ModItemData, AppItemData, PackageItemData, GameSaveItemData, TrainerGameItem, CustomItemData, the PS3 GameItemData
        /// (Game Cheats page) or GamePatchItemData (Games page). Returns false for anything else.
        /// </summary>
        private bool OpenDetails(object tag)
        {
            bool opened = false;
            ModItemData mod = tag as ModItemData;
            AppItemData app = tag as AppItemData;
            PackageItemData package = tag as PackageItemData;
            GameSaveItemData save = tag as GameSaveItemData;
            TrainerGameItem trainers = tag as TrainerGameItem;
            CustomItemData custom = tag as CustomItemData;
            GameItemData game = tag as GameItemData;
            GamePatchItemData patch = tag as GamePatchItemData;

            if (mod != null) { opened = DialogLauncher.ShowItemDetails(_form, _dialogs, _dialogs.Categories, mod); }
            else if (app != null) { opened = DialogLauncher.ShowItemAppDetails(_form, _dialogs, app); }
            else if (package != null) { opened = DialogLauncher.ShowItemPackageDetails(_form, _dialogs, package); }
            else if (save != null) { opened = DialogLauncher.ShowItemGameSaveDetails(_form, _dialogs, save); }
            else if (trainers != null) { opened = DialogLauncher.ShowGameTrainers(_form, _dialogs, trainers); }
            else if (custom != null) { opened = DialogLauncher.ShowCustomItemDetails(_form, _dialogs, custom); }
            else if (game != null) { opened = DialogLauncher.ShowItemGameCheats(_form, _dialogs, game); }
            else if (patch != null) { opened = DialogLauncher.ShowItemGamePatches(_form, _dialogs, patch); }

            if (opened)
            {
                ReloadActivePage();
            }
            else
            {
                _form.SetStatusText("Details not available for this item.");
            }
            return opened;
        }

        /// <summary>
        /// Download, Install and Uninstall buttons of a library page. install: true install, false uninstall, null download.
        /// A custom mod and a package go straight to the transfer dialog; a mod with exactly one file downloads it; every
        /// other case opens the details dialog, where the user picks the file.
        /// </summary>
        private void OnLibraryTransfer(LibraryPageBase page, LibraryRowInfo row, bool? install)
        {
            object tag = row == null ? null : row.Tag;

            CustomItemData custom = tag as CustomItemData;
            if (custom != null && install.HasValue)
            {
                // Old ShowTransferCustomModsDialog (MainWindow.cs:10155-10161): in-progress text, the transfer, then the final text (MW3-124, MW3-132).
                SetPageRowStatus(page, row, LibraryTransferStatus.Progress(install));
                DialogLauncher.ShowTransferCustom(_form, _dialogs, install.Value ? TransferType.InstallCustom : TransferType.UninstallCustom, custom);
                SetPageRowStatus(page, row, LibraryTransferStatus.Done(install));
                ReloadActivePage();
                return;
            }

            PackageItemData package = tag as PackageItemData;
            if (package != null)
            {
                // Packages (MW3-127, MW3-134): the same sequence as the old package transfer.
                TransferType type = !install.HasValue ? TransferType.DownloadPackage : (install.Value ? TransferType.InstallPackage : TransferType.UninstallPackage);
                SetPageRowStatus(page, row, LibraryTransferStatus.Progress(install));
                DialogLauncher.ShowTransferPackage(_form, _dialogs, type, package);
                SetPageRowStatus(page, row, LibraryTransferStatus.Done(install));
                ReloadActivePage();
                return;
            }

            // Old Download buttons (MainWindow.cs:7723-7730 Xbox mods: DownloadFiles.Last(); 8594-8601 PS4 games; 8897-8903 saves).
            // Only Download goes straight to the transfer. Install and Uninstall of a mod still open its details.
            ModItemData mod = tag as ModItemData;
            if (mod != null && !install.HasValue && mod.DownloadFiles != null && mod.DownloadFiles.Count > 0)
            {
                CategoryItem category = _dialogs.Categories == null ? null : mod.GetCategory(_dialogs.Categories);
                // MainWindow.cs:7723-7730 (Xbox) and :8273-8280 (PS4 homebrew): the last download file, as the old code.
                DownloadFiles file = mod.DownloadFiles[mod.DownloadFiles.Count - 1];
                // Old ShowTransferModsDialog (MainWindow.cs:10166-10169): Downloading..., the transfer, then Downloaded (MW3-133).
                SetPageRowStatus(page, row, LibraryStatus.Downloading);
                DialogLauncher.ShowTransferMod(_form, _dialogs, TransferType.DownloadMods, category, mod, file);
                SetPageRowStatus(page, row, LibraryStatus.Downloaded);
                ReloadActivePage();
                return;
            }

            AppItemData app = tag as AppItemData;
            if (app != null && !install.HasValue && app.DownloadFiles != null && app.DownloadFiles.Count > 0)
            {
                // Old TileItemGamesDownload (MainWindow.cs:8594-8601): the PS4 app's file list goes straight to the transfer.
                CategoryItem appCategory = _dialogs.Categories == null ? null : app.GetCategory(_dialogs.Categories);
                SetPageRowStatus(page, row, LibraryStatus.Downloading);
                DialogLauncher.ShowTransferApp(_form, _dialogs, TransferType.DownloadApplication, appCategory, app, app.DownloadFiles[0]);
                SetPageRowStatus(page, row, LibraryStatus.Downloaded);
                ReloadActivePage();
                return;
            }

            GameSaveItemData save = tag as GameSaveItemData;
            if (save != null && !install.HasValue && save.DownloadFiles != null && save.DownloadFiles.Count > 0)
            {
                // Old TileItemGameSavesDownload (MainWindow.cs:8897-8903): the save goes straight to the transfer. The file and
                // category follow the save dialog's own download rule (GameSaveDialog.cs:346-348): the last file, and the category by id.
                CategoryItem saveCategory = _dialogs.Categories == null || save.CategoryId == null ? null : _dialogs.Categories.GetCategoryById(save.CategoryId);
                DownloadFiles saveFile = save.DownloadFiles[save.DownloadFiles.Count - 1];
                SetPageRowStatus(page, row, LibraryStatus.Downloading);
                DialogLauncher.ShowTransferGameSave(_form, _dialogs, TransferType.DownloadGameSave, saveCategory, save, saveFile);
                SetPageRowStatus(page, row, LibraryStatus.Downloaded);
                ReloadActivePage();
                return;
            }

            OpenDetails(tag);
        }

        // ====================================================================================================
        // Helpers
        // ====================================================================================================

        // Sets the status text of one library row (old UpdateModsRowStatus*, MainWindow.cs:10001-10022). Nothing is set when the row
        // has no key or the page is missing; the page itself checks that the row is listed.
        // Game save transfers started from the save details dialog (ledger MW3-136). Old ShowTransferGameSavesFileDialog
        // (MainWindow.cs:10191-10196): DOWNLOADING / INSTALLING, then LABEL_DOWNLOADED / LABEL_INSTALLED on the same row.
        private void SetGameSaveRowStatus(object save, bool isDownload, bool finished)
        {
            // A download is install null; an install of a save is true (LibraryTransferStatus, checked by LibraryTransferStatusChecks).
            bool? install = isDownload ? (bool?)null : true;
            string status = finished ? LibraryTransferStatus.Done(install) : LibraryTransferStatus.Progress(install);
            foreach (LibraryPageBase page in _library.Values)
            {
                page.SetRowStatusByTag(save, status);
            }
        }

        private static void SetPageRowStatus(LibraryPageBase page, LibraryRowInfo row, string status)
        {
            if (page == null || row == null || row.Key == null)
            {
                return;
            }
            page.SetRowStatus(row.Key, status);
        }

        private void OpenExternal(string target)
        {
            if (string.IsNullOrEmpty(target))
            {
                return;
            }
            if (!WebLinks.OpenFolder(target))
            {
                _form.SetStatusText("Could not open folder " + target);
            }
        }

        private void OpenWebLinkInBrowser(string link)
        {
            if (!WebLinks.OpenWebLink(link))
            {
                _form.SetStatusText("Link not opened: " + link);
            }
        }

        private static string SafeDirectoryName(string path)
        {
            try
            {
                return string.IsNullOrEmpty(path) ? null : Path.GetDirectoryName(path);
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        /// <summary>Runs an action on the UI thread. Dropped when the form is gone or its handle does not exist yet on another thread.</summary>
        private void Post(Action action)
        {
            Form form = _form;
            if (form == null || form.IsDisposed)
            {
                return;
            }
            if (!form.InvokeRequired)
            {
                action();
                return;
            }
            if (!form.IsHandleCreated)
            {
                return;
            }
            try
            {
                form.BeginInvoke(action);
            }
            catch (InvalidOperationException)
            {
                // The form closed between the check and the call.
            }
        }

        /// <summary>
        /// Observes an async task started from a synchronous event handler: an exception goes to AppHost.SetStatus
        /// instead of the unobserved-task void.
        /// </summary>
        private static async void RunSafe(Task task)
        {
            try
            {
                await task;
            }
            catch (Exception ex)
            {
                AppHost.SetStatus("Command failed: " + ex.Message, ex);
            }
        }
    }
}

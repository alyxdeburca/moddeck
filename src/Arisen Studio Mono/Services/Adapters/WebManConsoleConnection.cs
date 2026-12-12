using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ArisenStudio.Extensions;
using ArisenStudio.Forms.Pages;
using ArisenStudio.Localization;
using ArisenStudio.Models.Resources;
using ArisenStudio.Runtime;
using ArisenStudio.Shell;
using ArisenStudio.Services.Extra;
using ArisenStudio.Shell.Wiring;

namespace ArisenStudio.Services.Adapters
{
    /// <summary>
    /// The console connection for PS3 and PS4 profiles. PS3 (old MainWindow.cs:1120-1162): the FTP session first
    /// (<see cref="Ps3FtpSession" /> with the PS3 settings), then the webMAN check and the connected popup, and only then the
    /// connected state. PS4 (old MainWindow.cs:1214-1223): the FTP session with the PS4 settings and nothing else. No webMAN
    /// request is ever sent for a PS4 profile, and no webMAN request is sent by <see cref="RunCommandAsync" /> for one.
    /// Implements <see cref="IConsoleConnection" />. The constructor does no I/O. A socket opens only inside
    /// <see cref="ConnectAsync" />, which the shell calls on an explicit user connect, never at startup.
    /// The Xbox 360 (JRPC) branch of the old app is not ported. Unverified: needs hardware (a PS3 with webMAN, a PS4
    /// with an FTP server on port 9090).
    /// </summary>
    internal sealed class WebManConsoleConnection : IConsoleConnection
    {
        // Old en_US.resx CONNECTED_NOTIFICATION (en_US.resx:247-248), shown when webMAN answers. The saved language is used
        // when one is installed. The fallback is the settled Q-041 text ("Connected to Arisen Studio"), used only when no
        // resource is found.
        private static string ConnectedNotification
        {
            get { return ResourceText.Get("CONNECTED_NOTIFICATION", "Connected to ModDeck"); }
        }

        // Longest wait for the read-only webMAN check after the FTP login. No answer in time means "not installed".
        private const int ProbeTimeoutMilliseconds = 5000;

        // Old en_US.resx UNABLE_TO_CONNECT (en_US.resx:1698-1699), the status the old PS4 branch showed (old :1267).
        private const string Ps4UnableToConnect = "Unable to connect to console.";

        private readonly string _hostAddress;
        private readonly SynchronizationContext _uiContext;
        private readonly Ps3FtpSession _ftp;
        private readonly FtpSessionSettings _ps4Settings;
        private readonly FtpService _ftpService;
        private readonly IConsoleFileService _fileService;
        private readonly object _gate = new object();
        private ConsoleProfile _profile;
        private string _connectedAddress;
        private bool _webManInstalled;
        private bool _connecting;
        private int _generation;

        /// <param name="hostAddress">
        /// Fallback console address, used by <see cref="ConnectAsync" /> only when the profile has no address.
        /// </param>
        /// <param name="ftp">The FTP session. It creates the FTP client on a successful connect only.</param>
        public WebManConsoleConnection(string hostAddress, Ps3FtpSession ftp)
            : this(hostAddress, ftp, FtpSessionSettings.Ps4)
        {
        }

        /// <param name="ps4Settings">
        /// The PS4 FTP settings. The shell uses <see cref="FtpSessionSettings.Ps4" /> (the public constructor). The
        /// self-checks pass a closed port here to test the failure path.
        /// </param>
        internal WebManConsoleConnection(string hostAddress, Ps3FtpSession ftp, FtpSessionSettings ps4Settings)
        {
            if (ftp == null)
            {
                throw new ArgumentNullException("ftp");
            }
            if (ps4Settings == null)
            {
                throw new ArgumentNullException("ps4Settings");
            }

            _hostAddress = hostAddress;
            _ftp = ftp;
            _ps4Settings = ps4Settings;
            // Captured here (no I/O) so that Changed and status updates can be raised on the UI thread.
            _uiContext = SynchronizationContext.Current;
            _ftpService = new FtpService(ftp.GetClient, null);
            // Ps3ConsoleFileService has the full file operations (old MainWindow.cs:3581, :4296, :4374, :4496, :4538).
            // An empty AdapterContext reads AppHost.Settings. FtpConsoleFileService stays unregistered and unconstructed.
            // D-168: RemoteEntryGuard is ON. Delete, rename and download refuse a path that ConsolePathGuard rejects.
            _fileService = new RemoteEntryGuard(new Ps3ConsoleFileService(_ftpService, ftp.GetClient, new AdapterContext()), true);
        }

        public bool IsConnected
        {
            get { lock (_gate) { return _profile != null; } }
        }

        public ConsoleProfile Profile
        {
            get { lock (_gate) { return _profile; } }
        }

        public bool WebManInstalled
        {
            get { lock (_gate) { return _profile != null && _webManInstalled; } }
        }

        /// <summary>Not populated: webMAN's current-game check (GetGameAsync) is async and this property is sync.</summary>
        public string CurrentGameName
        {
            get { return null; }
        }

        /// <summary>
        /// The file service over the session's FTP client (Ps3ConsoleFileService: list, download, upload, delete, rename, create folder).
        /// Null when not connected, and
        /// null for a PS4: the old PS4 file manager never started (old MainWindow.cs:1363-1368, the start is inside #if !DEBUG
        /// after the PS4 check), and <see cref="ConsoleFileServices" /> reads the PS3 path for any console.
        /// </summary>
        public IConsoleFileService FileService
        {
            get
            {
                ConsoleProfile profile = Profile;
                return profile != null && profile.Platform == ArisenStudio.Platform.PS3 ? _fileService : null;
            }
        }

        public event EventHandler Changed;

        /// <summary>
        /// Connects to a PS3 or PS4 at the profile's address. PS3, in the old order (old MainWindow.cs:1120-1162): FTP first,
        /// then the webMAN check (a read-only GET, <see cref="Ps3WebManPresence.ProbeAsync" />; the old LED write at :1160 is not
        /// used), then the connected popup when webMAN answered (old NotifyIfWebManInstalled, :1162 and :1276-1282). PS4, in the
        /// old PS4 order (old :1214-1223): FTP only. Returns true when the connection is up. Otherwise returns false and reports
        /// the reason through AppHost.SetStatus. The connection password is never part of a status line. Xbox 360 is refused.
        /// </summary>
        public async Task<bool> ConnectAsync(ConsoleProfile profile)
        {
            try
            {
                if (profile == null)
                {
                    ReportOnUi("No console profile is set.", null);
                    return false;
                }

                bool ps4 = profile.Platform == ArisenStudio.Platform.PS4;
                if (profile.Platform != ArisenStudio.Platform.PS3 && !ps4)
                {
                    // The old Xbox 360 (JRPC) branch is not ported.
                    ReportOnUi("Connecting to this console type is not available yet.", null);
                    return false;
                }

                string address = string.IsNullOrWhiteSpace(profile.Address) ? _hostAddress : profile.Address;
                if (string.IsNullOrWhiteSpace(address))
                {
                    ReportOnUi("No console address is set.", null);
                    return false;
                }
                // Not trimmed: the old app passed ConsoleProfile.Address as it is (old MainWindow.cs:1122).
                // D-113 / D-161 (W3): a user part (user:pass@host), an IPv6 or colon-prefixed value, or a bad port is refused here,
                // before any socket opens, so the FTP password never reaches the plain-HTTP webMAN probe URL. The reason never
                // includes the address.
                string addressProblem;
                if (!WebManMountUrls.TryBuildHost(address, out addressProblem))
                {
                    ReportOnUi(addressProblem, null);
                    return false;
                }

                int generation;
                lock (_gate)
                {
                    if (_connecting)
                    {
                        // A second click while the first connect is still opening. The first connect reports its result.
                        return false;
                    }
                    _connecting = true;
                    generation = _generation;
                }

                try
                {
                    if (ps4)
                    {
                        return await ConnectPs4Async(profile, address, generation).ConfigureAwait(false);
                    }

                    await _ftp.ConnectAsync(profile, address).ConfigureAwait(false);

                    // Read-only check. Not WebManExtensions.IsWebManInstalled: that one writes the console LED and always
                    // answers true (deviation, see the report).
                    bool installed = await Ps3WebManPresence.ProbeAsync(address, ProbeTimeoutMilliseconds).ConfigureAwait(false);
                    if (installed)
                    {
                        await Task.Run(() => WebManExtensions.NotifyPopup(address, ConnectedNotification)).ConfigureAwait(false);
                    }

                    lock (_gate)
                    {
                        if (generation != _generation)
                        {
                            // Disconnect ran during the connect. It has already closed the FTP session.
                            return false;
                        }

                        _profile = profile;
                        _connectedAddress = address;
                        _webManInstalled = installed;
                        // FTP download hook (AppHost.FtpDownloadFile, read by BackupFilesData). Set inside the same lock as the
                        // generation check, so a disconnect that ran during the connect cannot leave it set.
                        _ftpService.RegisterWithAppHost();
                    }

                    RaiseChangedOnUi();
                    return true;
                }
                catch (OperationCanceledException)
                {
                    // Disconnect or a newer connect closed the FTP session during the connect. Nothing to report.
                    return false;
                }
                finally
                {
                    lock (_gate)
                    {
                        _connecting = false;
                    }
                }
            }
            catch (Exception ex)
            {
                AppHost.Logger?.Invoke(ex, "Unable to connect to the console. Error: " + ex.Message);
                ReportOnUi("Unable to connect to console. Error: " + ex.Message, ex);
                return false;
            }
        }

        /// <summary>
        /// The PS4 connect (old MainWindow.cs:1214-1223): FTP on the PS4 settings, then the connected state. No webMAN request
        /// is sent: the old webMAN probe and popup are commented out for PS4 (old :1225-1227). A refused or unreachable console
        /// reports the old UNABLE_TO_CONNECT status (old :1265-1267) through AppHost.SetStatus, and the exception goes to the
        /// log. The old modal error box is not shown (status line only, as the PS3 path).
        /// </summary>
        private async Task<bool> ConnectPs4Async(ConsoleProfile profile, string address, int generation)
        {
            try
            {
                await _ftp.ConnectAsync(profile, address, _ps4Settings).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Disconnect ran during the connect. Nothing to report.
                return false;
            }
            catch (Exception ex)
            {
                AppHost.Logger?.Invoke(ex, "Unable to connect to the PS4 FTP server. Error: " + ex.Message);
                ReportOnUi(Ps4UnableToConnect, ex);
                return false;
            }

            lock (_gate)
            {
                if (generation != _generation)
                {
                    // Disconnect ran after the FTP connect succeeded. It has already closed the FTP session.
                    return false;
                }

                _profile = profile;
                _connectedAddress = address;
                _webManInstalled = false;
            }

            RaiseChangedOnUi();
            return true;
        }

        /// <summary>
        /// Closes the FTP session and clears the connected state. Also cancels a connect that is still opening. Sends
        /// nothing to the console: webMAN keeps no session. The FTP close is the dispose the old DisconnectConsole made
        /// (old MainWindow.cs:1294-1299).
        /// </summary>
        public void Disconnect()
        {
            try
            {
                lock (_gate)
                {
                    _generation++;
                    _profile = null;
                    _connectedAddress = null;
                    _webManInstalled = false;
                    ReleaseFtpDownloadHook(_ftpService);
                }

                _ftp.Close();
                RaiseChangedOnUi();
            }
            catch (Exception ex)
            {
                AppHost.Logger?.Invoke(ex, "Unable to disconnect the console connection. Error: " + ex.Message);
            }
        }

#if SELFCHECK
        /// <summary>
        /// Self-check seam: marks the connection as connected to <paramref name="profile" /> with no FTP login and no webMAN
        /// check, so the mount path can be checked against the loopback fake. Not present in a normal build.
        /// </summary>
        internal void MarkConnectedForSelfCheck(ConsoleProfile profile)
        {
            lock (_gate)
            {
                _profile = profile;
                _connectedAddress = profile == null ? null : profile.Address;
                _webManInstalled = false;
            }
        }
#endif

        /// <summary>
        /// Maps the webMAN ribbon ids to the existing helpers and sends the request on a worker thread. Returns true
        /// when the request was sent. The helpers do not return a response or throw, so true does not confirm the
        /// console acted on it. Returns false for ids that are not webMAN commands and when not connected.
        /// </summary>
        public async Task<bool> RunCommandAsync(string commandId, string argument)
        {
            try
            {
                ConsoleProfile profile;
                string connectedAddress;
                lock (_gate)
                {
                    profile = _profile;
                    connectedAddress = _connectedAddress;
                }

                if (profile == null)
                {
                    ReportOnUi("webMAN Commands - No console profile is set.", null);
                    return false;
                }

                if (profile.Platform != ArisenStudio.Platform.PS3)
                {
                    // PS4 has no webMAN. Nothing is sent to a non-PS3 console, and no status is written.
                    return false;
                }

                // Q-100: a profile with no connected address sends nothing; the connected profile is the only host source.
                if (string.IsNullOrEmpty(connectedAddress))
                {
                    ReportOnUi("webMAN Commands - Not connected to a console.", null);
                    return false;
                }

                string address = connectedAddress;
                Action send;

                switch (commandId)
                {
                    case RibbonCommandIds.ToolsPsPowerShutdown:
                        send = () => WebManExtensions.Power(address, WebManExtensions.PowerFlags.Shutdown);
                        break;
                    case RibbonCommandIds.ToolsPsPowerRestart:
                        send = () => WebManExtensions.Power(address, WebManExtensions.PowerFlags.Restart);
                        break;
                    case RibbonCommandIds.ToolsPsPowerSoftReboot:
                        send = () => WebManExtensions.Power(address, WebManExtensions.PowerFlags.SoftReboot);
                        break;
                    case RibbonCommandIds.ToolsPsPowerHardReboot:
                        send = () => WebManExtensions.Power(address, WebManExtensions.PowerFlags.HardReboot);
                        break;
                    case RibbonCommandIds.ToolsPsPowerQuickReboot:
                        send = () => WebManExtensions.Power(address, WebManExtensions.PowerFlags.QuickReboot);
                        break;
                    case RibbonCommandIds.ToolsPsGamesUnmount:
                        send = () => WebManExtensions.Unmount(address);
                        break;
                    case RibbonCommandIds.ToolsPsGamesLaunchGame:
                        send = () => WebManExtensions.LaunchGame(address);
                        break;
                    case RibbonCommandIds.ToolsPsGamesMountBd:
                        // The argument is the game path chosen by the caller (ShellController.MountGameAsync).
                        return await SendMountAsync(ArisenStudio.Services.WebManMountUrls.GameKind.Bd, profile, argument).ConfigureAwait(false);
                    case RibbonCommandIds.ToolsPsGamesMountIso:
                        return await SendMountAsync(ArisenStudio.Services.WebManMountUrls.GameKind.Iso, profile, argument).ConfigureAwait(false);
                    case RibbonCommandIds.ToolsPsGamesMountPsn:
                        return await SendMountAsync(ArisenStudio.Services.WebManMountUrls.GameKind.Psn, profile, argument).ConfigureAwait(false);
                    case RibbonCommandIds.ToolsPsNotifyMessage:
                        if (string.IsNullOrEmpty(argument))
                        {
                            return false;
                        }
                        send = () => WebManExtensions.NotifyPopup(address, argument);
                        break;
                    default:
                        // Not a webMAN helper here: OpenGUI, VirtualController, Xbox ids.
                        return false;
                }

                await Task.Run(send).ConfigureAwait(false);
                return true;
            }
            catch (Exception ex)
            {
                AppHost.Logger?.Invoke(ex, "Unable to run the webMAN command " + commandId + ". Error: " + ex.Message);
                ReportOnUi("webMAN Commands - Failed: " + ex.Message, ex);
                return false;
            }
        }

        /// <summary>
        /// Clears AppHost.FtpDownloadFile only when <paramref name="owner" /> set it (the delegate's target is the owner).
        /// A hook set by anything else is left alone. Disconnect calls it under the connection lock.
        /// </summary>
        internal static void ReleaseFtpDownloadHook(FtpService owner)
        {
            Func<string, string, Task> hook = AppHost.FtpDownloadFile;
            if (hook != null && owner != null && object.ReferenceEquals(hook.Target, owner))
            {
                AppHost.FtpDownloadFile = null;
            }
        }

        /// <summary>
        /// Sends one game mount to the connected PS3. The host is the profile address only. The command and the host are
        /// built and checked by <see cref="ArisenStudio.Services.WebManMountUrls" />. Returns false, and sends nothing, when
        /// the profile is not a PS3 or the game path is refused. Old MainWindow.cs:927, :956 and :985 sent the same
        /// mount_ps3 request with no check.
        /// </summary>
        private async Task<bool> SendMountAsync(ArisenStudio.Services.WebManMountUrls.GameKind kind, ConsoleProfile profile, string consolePath)
        {
            if (profile.Platform != ArisenStudio.Platform.PS3)
            {
                ReportOnUi("webMAN Commands - Mount needs a PS3 console.", null);
                return false;
            }

            string host;
            string command;
            string reason;
            if (!ArisenStudio.Services.WebManMountUrls.TryBuildMount(kind, profile.Address, consolePath, out host, out command, out reason))
            {
                ReportOnUi("webMAN Commands - " + reason, null);
                return false;
            }

            await Task.Run(() => WebManExtensions.SendMountCommand(host, command)).ConfigureAwait(false);
            return true;
        }

        /// <summary>Xbox scan is not part of webMAN. Always empty.</summary>
        public IEnumerable<ConsoleProfile> ScanXboxConsoles()
        {
            return new ConsoleProfile[0];
        }

        private void RaiseChangedOnUi()
        {
            RunOnUi(() =>
            {
                EventHandler handler = Changed;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            });
        }

        private void ReportOnUi(string status, Exception exception)
        {
            RunOnUi(() => AppHost.SetStatus(status, exception));
        }

        private void RunOnUi(Action action)
        {
            SynchronizationContext context = _uiContext;
            if (context == null || SynchronizationContext.Current == context)
            {
                InvokeSafely(action);
                return;
            }

            context.Post(_ => InvokeSafely(action), null);
        }

        private static void InvokeSafely(Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                AppHost.Logger?.Invoke(ex, "webMAN console connection UI callback failed. Error: " + ex.Message);
            }
        }
    }
}

using System;
using System.Net;
using System.Threading.Tasks;
using ArisenStudio.Models.Resources;
using ArisenStudio.Runtime;
using FluentFTP;

namespace ArisenStudio.Services.Adapters
{
    /// <summary>
    /// The FTP connection to a PS3 or a PS4, built the way the old app built it in MainWindow.ConnectConsole (old
    /// MainWindow.cs:1120-1157 for PS3, :1214-1223 for PS4). The session owns one <see cref="AsyncFtpClient" /> at a time.
    /// The console family is chosen per connect by an <see cref="FtpSessionSettings" /> value (port, login, connect call,
    /// timeouts), so the session has no console-specific code. Creating the session and building a client do no I/O. A
    /// socket opens only in <see cref="ConnectAsync(ConsoleProfile, string, FtpSessionSettings)" />, which the shell calls on
    /// an explicit user connect (ShellController.ConnectFlowAsync), never at startup or on page open.
    /// <para>
    /// The 2-argument overloads use the PS3 settings, or the control port given to the constructor, so the PS3 self-checks
    /// are unchanged. The profile's PassiveMode and Port fields are not read, as in the old code. Passwords go to FluentFTP
    /// only. They are never logged and never put in a status line.
    /// </para>
    /// <para>
    /// Not compiled or run. Connecting to a real console is unverified: needs hardware.
    /// </para>
    /// </summary>
    internal sealed class Ps3FtpSession : IDisposable
    {
        /// <summary>Control port of the old PS3 branch (old MainWindow.cs:1123).</summary>
        public const int DefaultControlPort = 21;

        /// <summary>Connect, read and data timeouts of the old PS3 and PS4 branches (old MainWindow.cs:1131-1134), in milliseconds.</summary>
        public const int TimeoutMilliseconds = 90000;

        // Old MainWindow.cs:1125. Used by FtpSessionSettings when the profile uses the default login.
        internal const string AnonymousUser = "anonymous";
        internal const string AnonymousPassword = "anonymous";

        private readonly object _gate = new object();
        private readonly FtpSessionSettings _defaultSettings;
        private AsyncFtpClient _client;
        private int _generation;

        /// <summary>Creates a session with the PS3 settings on the default control port (21). Does no I/O.</summary>
        public Ps3FtpSession()
            : this(DefaultControlPort)
        {
        }

        /// <param name="controlPort">The control port for the 2-argument overloads. Only the self-checks pass another value.</param>
        internal Ps3FtpSession(int controlPort)
        {
            _defaultSettings = FtpSessionSettings.Ps3.WithControlPort(controlPort);
        }

        /// <param name="settings">Settings for the 2-argument overloads. Only the self-checks pass them, to use short timeouts.</param>
        internal Ps3FtpSession(FtpSessionSettings settings)
        {
            _defaultSettings = settings;
        }

        /// <summary>
        /// The connected client, or null when no connect has succeeded (or the session was closed). FtpService asks for the
        /// client on each use and turns null into "There is no FTP connection to the console."
        /// </summary>
        public AsyncFtpClient GetClient()
        {
            lock (_gate)
            {
                return _client;
            }
        }

        /// <summary>Builds a client with the PS3 (or constructor) settings. Does no I/O.</summary>
        internal AsyncFtpClient CreateClient(ConsoleProfile profile, string host)
        {
            return CreateClient(profile, host, _defaultSettings);
        }

        /// <summary>
        /// Builds a client for one profile with the given settings. Does no I/O. <paramref name="host" /> is the console
        /// address; surrounding white space is removed.
        /// </summary>
        internal AsyncFtpClient CreateClient(ConsoleProfile profile, string host, FtpSessionSettings settings)
        {
            if (profile == null)
            {
                throw new ArgumentNullException("profile");
            }
            if (string.IsNullOrWhiteSpace(host))
            {
                throw new ArgumentException("No console address is set.", "host");
            }
            if (settings == null)
            {
                throw new ArgumentNullException("settings");
            }

            return new AsyncFtpClient
            {
                Host = host,
                Port = settings.ControlPort,
                Credentials = settings.CredentialsFor(profile),
                Config = new()
                {
                    SocketKeepAlive = true,
                    DataConnectionType = FtpDataConnectionType.PASV,
                    ReadTimeout = settings.TimeoutMilliseconds,
                    ConnectTimeout = settings.TimeoutMilliseconds,
                    DataConnectionConnectTimeout = settings.TimeoutMilliseconds,
                    DataConnectionReadTimeout = settings.TimeoutMilliseconds
                },
            };
        }

        /// <summary>Connects with the PS3 (or constructor) settings. See the 3-argument overload.</summary>
        public Task ConnectAsync(ConsoleProfile profile, string host)
        {
            return ConnectAsync(profile, host, _defaultSettings);
        }

        /// <summary>
        /// Connects a new client for the profile and keeps it when the connect succeeds. A client from an earlier connect
        /// is closed first. Throws when the console does not answer; the new client is disposed then. Throws
        /// <see cref="OperationCanceledException" /> when <see cref="Close" /> ran while the connect was opening.
        /// </summary>
        public async Task ConnectAsync(ConsoleProfile profile, string host, FtpSessionSettings settings)
        {
            Close();

            AsyncFtpClient client = CreateClient(profile, host, settings);
            int generation;
            lock (_gate)
            {
                generation = _generation;
            }

            bool keep = false;
            try
            {
                if (settings.ConnectCall == FtpConnectCall.Connect)
                {
                    // Old MainWindow.cs:1223 (PS4) calls FtpClient.Connect(). Awaited here so that a refused connect
                    // surfaces as an exception. UNVERIFIED: if Connect() returns void in FluentFTP 53.0.1, drop the await.
                    await client.Connect().ConfigureAwait(false);
                }
                else
                {
                    // Old MainWindow.cs:1157 (PS3) calls FtpClient.AutoConnect() on the UI thread. Awaited here instead.
                    await client.AutoConnect().ConfigureAwait(false);

                    // FluentFTP's AutoConnect reports a failed attempt by returning without throwing (the old app ignored it:
                    // MainWindow.cs:1157). A connect that left the client closed must fail here, or the shell shows a console
                    // as connected when nothing answered.
                    if (!client.IsConnected)
                    {
                        throw new InvalidOperationException("The console did not accept the FTP connection.");
                    }
                }

                lock (_gate)
                {
                    if (generation == _generation)
                    {
                        _client = client;
                        keep = true;
                    }
                }

                if (!keep)
                {
                    throw new OperationCanceledException("The FTP connection was closed while it was opening.");
                }
            }
            finally
            {
                if (!keep)
                {
                    DisposeQuietly(client);
                }
            }
        }

        /// <summary>
        /// Disposes the current client, if any. A connect that is still opening is not stopped: its AutoConnect runs to its
        /// own timeouts, and when it returns, its client is disposed and that connect throws
        /// <see cref="OperationCanceledException" />. Errors are logged and ignored, as the old DisconnectConsole ignored them
        /// (old MainWindow.cs:1294-1299): a powered-off console throws here.
        /// </summary>
        public void Close()
        {
            AsyncFtpClient client;
            lock (_gate)
            {
                _generation++;
                client = _client;
                _client = null;
            }

            DisposeQuietly(client);
        }

        /// <summary>Same as <see cref="Close" />.</summary>
        public void Dispose()
        {
            Close();
        }

        private static void DisposeQuietly(AsyncFtpClient client)
        {
            if (client == null)
            {
                return;
            }

            try
            {
                client.Dispose();
            }
            catch (Exception ex)
            {
                AppHost.Logger?.Invoke(ex, "Unable to close the FTP connection to the console.");
            }
        }
    }
}

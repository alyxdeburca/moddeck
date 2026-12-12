using System;
using System.Net;
using ArisenStudio.Models.Resources;

namespace ArisenStudio.Services.Adapters
{
    /// <summary>How the FTP login is chosen for a console family.</summary>
    internal enum FtpLoginRule
    {
        /// <summary>
        /// Anonymous when the profile uses the default login, otherwise the profile's own user name and password
        /// (old PS3 branch, old MainWindow.cs:1124-1126).
        /// </summary>
        ProfileOrAnonymous,

        /// <summary>Empty user name and empty password (old PS4 branch, old MainWindow.cs:1218).</summary>
        Empty
    }

    /// <summary>Which FluentFTP call opens the control connection.</summary>
    internal enum FtpConnectCall
    {
        /// <summary>AutoConnect, as the old PS3 branch (old MainWindow.cs:1157).</summary>
        AutoConnect,

        /// <summary>Connect, as the old PS4 branch (old MainWindow.cs:1223).</summary>
        Connect
    }

    /// <summary>
    /// The per-console-family FTP settings, as a value. <see cref="Ps3FtpSession" /> takes one per connect, so the PS3 and
    /// PS4 connects share one session class with no copied code. Creating a value does no I/O.
    /// <para>
    /// Old PS4 values (old MainWindow.cs:1214-1221): port 9090, empty login, PASV, 90 second timeouts, Connect().
    /// Old PS3 values (old MainWindow.cs:1120-1136): port 21, default or profile login, PASV, 90 second timeouts, AutoConnect().
    /// The data connection type is PASV for both, and is fixed in <see cref="Ps3FtpSession" />.
    /// </para>
    /// <para>Not compiled or run. Unverified: needs hardware.</para>
    /// </summary>
    internal sealed class FtpSessionSettings
    {
        /// <summary>The old PS3 branch (old MainWindow.cs:1120-1136).</summary>
        public static readonly FtpSessionSettings Ps3 = new FtpSessionSettings(
            Ps3FtpSession.DefaultControlPort, FtpLoginRule.ProfileOrAnonymous, FtpConnectCall.AutoConnect, Ps3FtpSession.TimeoutMilliseconds);

        /// <summary>The old PS4 branch (old MainWindow.cs:1214-1223). FTP only: no webMAN request follows it.</summary>
        public static readonly FtpSessionSettings Ps4 = new FtpSessionSettings(
            9090, FtpLoginRule.Empty, FtpConnectCall.Connect, Ps3FtpSession.TimeoutMilliseconds);

        /// <param name="controlPort">The FTP control port, 1 to 65535.</param>
        /// <param name="loginRule">How the login is chosen.</param>
        /// <param name="connectCall">Which FluentFTP call opens the connection.</param>
        /// <param name="timeoutMilliseconds">The connect, read and data timeouts, in milliseconds (greater than zero).</param>
        public FtpSessionSettings(int controlPort, FtpLoginRule loginRule, FtpConnectCall connectCall, int timeoutMilliseconds)
        {
            if (controlPort < 1 || controlPort > 65535)
            {
                throw new ArgumentOutOfRangeException("controlPort");
            }
            if (timeoutMilliseconds <= 0)
            {
                throw new ArgumentOutOfRangeException("timeoutMilliseconds");
            }

            ControlPort = controlPort;
            LoginRule = loginRule;
            ConnectCall = connectCall;
            TimeoutMilliseconds = timeoutMilliseconds;
        }

        /// <summary>The FTP control port.</summary>
        public int ControlPort { get; private set; }

        /// <summary>How the login is chosen.</summary>
        public FtpLoginRule LoginRule { get; private set; }

        /// <summary>Which FluentFTP call opens the connection.</summary>
        public FtpConnectCall ConnectCall { get; private set; }

        /// <summary>The connect, read and data timeouts, in milliseconds.</summary>
        public int TimeoutMilliseconds { get; private set; }

        /// <summary>
        /// The same settings on another control port. Only the self-checks use it, to point a connect at a port that
        /// is known to be closed. The shell always uses <see cref="Ps3" /> or <see cref="Ps4" />.
        /// </summary>
        public FtpSessionSettings WithControlPort(int controlPort)
        {
            return new FtpSessionSettings(controlPort, LoginRule, ConnectCall, TimeoutMilliseconds);
        }

        /// <summary>
        /// The login for one profile. Never logged. The password goes to FluentFTP only.
        /// </summary>
        public NetworkCredential CredentialsFor(ConsoleProfile profile)
        {
            if (profile == null)
            {
                throw new ArgumentNullException("profile");
            }

            if (LoginRule == FtpLoginRule.Empty)
            {
                return new NetworkCredential(string.Empty, string.Empty);
            }

            return profile.UseDefaultLogin
                ? new NetworkCredential(Ps3FtpSession.AnonymousUser, Ps3FtpSession.AnonymousPassword)
                : new NetworkCredential(profile.Username, profile.Password);
        }
    }
}

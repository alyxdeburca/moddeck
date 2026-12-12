#if SELFCHECK
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using FluentFTP;
using ArisenStudio.Extensions;
using ArisenStudio.Models.Resources;
using ArisenStudio.Runtime;
using ArisenStudio.Services.Adapters;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for the PS4 connect path: the PS4 FTP settings (old MainWindow.cs:1214-1221), the client they build, the
    /// PS4 connect failure (old UNABLE_TO_CONNECT status), and the rule that a PS4 profile sends no webMAN request.
    /// Loopback only: 127.0.0.1, and ports that were just released so nothing listens on them. 192.0.2.1 (TEST-NET-1) is used
    /// only where no socket is opened. The PS4 control port is replaced by a closed port through the internal settings seam,
    /// so the check never depends on what runs on port 9090 of the build host.
    /// Not covered: a successful PS4 FTP connect and its state. That needs an FTP responder or a PS4 (unverified: needs hardware).
    /// Not compiled or run when written.
    /// </summary>
    internal static class Ps4ConnectChecks
    {
        // A password that must never appear in a status line. The PS4 branch sends none, but the check uses a profile
        // that has one.
        private const string PasswordSentinel = "pw-sentinel-4417";

        // Old en_US.resx UNABLE_TO_CONNECT (en_US.resx:1698-1699).
        private const string UnableToConnectText = "Unable to connect to console.";

        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("Ps4Connect.Settings.MatchesOldPs4", SettingsMatchOldPs4));
            cases.Add(new SelfCheckCase("Ps4Connect.Settings.Ps3Unchanged", SettingsPs3Unchanged));
            cases.Add(new SelfCheckCase("Ps4Connect.Client.EmptyCredentials", ClientHasEmptyCredentials));
            cases.Add(new SelfCheckCase("Ps4Connect.FtpRefused.FailsFastUnableToConnect", FtpRefusedFailsFast));
            cases.Add(new SelfCheckCase("Ps4Connect.NoWebManRequest.ZeroRequests", NoWebManRequestOnPs4));
        }

        // (1) The PS4 values are the old PS4 values (old MainWindow.cs:1214-1221). Creating the value does no I/O.
        private static void SettingsMatchOldPs4()
        {
            FtpSessionSettings ps4 = FtpSessionSettings.Ps4;
            SelfCheckAssert.Equal(9090, ps4.ControlPort, "PS4 control port");
            SelfCheckAssert.True(ps4.LoginRule == FtpLoginRule.Empty, "PS4 login rule is not the empty login");
            SelfCheckAssert.True(ps4.ConnectCall == FtpConnectCall.Connect, "PS4 connect call is not Connect()");
            SelfCheckAssert.Equal(90000, ps4.TimeoutMilliseconds, "PS4 timeout");
        }

        // (2) The PS3 values did not change with the settings refactor (old MainWindow.cs:1120-1136).
        private static void SettingsPs3Unchanged()
        {
            FtpSessionSettings ps3 = FtpSessionSettings.Ps3;
            SelfCheckAssert.Equal(21, ps3.ControlPort, "PS3 control port");
            SelfCheckAssert.True(ps3.LoginRule == FtpLoginRule.ProfileOrAnonymous, "PS3 login rule changed");
            SelfCheckAssert.True(ps3.ConnectCall == FtpConnectCall.AutoConnect, "PS3 connect call changed");
            SelfCheckAssert.Equal(90000, ps3.TimeoutMilliseconds, "PS3 timeout");
        }

        // (3) The PS4 client has the old PS4 settings and an empty login, even with a user name and password on the profile.
        private static void ClientHasEmptyCredentials()
        {
            ConsoleProfile profile = new ConsoleProfile
            {
                Name = "PS4 test",
                Platform = ArisenStudio.Platform.PS4,
                Address = "192.0.2.1",
                UseDefaultLogin = false,
                Username = "tester",
                Password = PasswordSentinel
            };

            Ps3FtpSession session = new Ps3FtpSession();
            using (AsyncFtpClient client = session.CreateClient(profile, "192.0.2.1", FtpSessionSettings.Ps4))
            {
                SelfCheckAssert.Equal("192.0.2.1", client.Host, "Host");
                SelfCheckAssert.Equal(9090, client.Port, "control port");
                SelfCheckAssert.Equal(string.Empty, client.Credentials.UserName, "user name");
                SelfCheckAssert.Equal(string.Empty, client.Credentials.Password, "password");
                SelfCheckAssert.Equal(FtpDataConnectionType.PASV, client.Config.DataConnectionType, "data connection type");
                SelfCheckAssert.True(client.Config.SocketKeepAlive, "SocketKeepAlive");
                SelfCheckAssert.Equal(90000, client.Config.ReadTimeout, "ReadTimeout");
                SelfCheckAssert.Equal(90000, client.Config.ConnectTimeout, "ConnectTimeout");
                SelfCheckAssert.Equal(90000, client.Config.DataConnectionConnectTimeout, "DataConnectionConnectTimeout");
                SelfCheckAssert.Equal(90000, client.Config.DataConnectionReadTimeout, "DataConnectionReadTimeout");
            }
        }

        // (4) Nothing listens on the PS4 FTP port (a closed port through the seam). The connect fails quickly with the old
        // status text, and the connection keeps no state and no file service.
        private static void FtpRefusedFailsFast()
        {
            int port = ClosedPort();
            ConsoleProfile profile = new ConsoleProfile
            {
                Name = "PS4 test",
                Platform = ArisenStudio.Platform.PS4,
                Address = "127.0.0.1",
                UseDefaultLogin = false,
                Username = "tester",
                Password = PasswordSentinel
            };

            List<string> statuses = new List<string>();
            EventHandler<StatusEventArgs> capture = delegate (object sender, StatusEventArgs e)
            {
                statuses.Add(e.Status);
            };

            WebManConsoleConnection[] holder = new WebManConsoleConnection[1];
            Stopwatch clock = Stopwatch.StartNew();
            bool ok;

            AppHost.StatusChanged += capture;
            try
            {
                ok = ConnectPs4Off(port, profile, holder);
            }
            finally
            {
                AppHost.StatusChanged -= capture;
            }
            clock.Stop();

            SelfCheckAssert.True(!ok, "ConnectAsync returned true with nothing listening on the PS4 FTP port");
            SelfCheckAssert.True(!holder[0].IsConnected, "IsConnected after a failed PS4 connect");
            SelfCheckAssert.True(holder[0].Profile == null, "Profile after a failed PS4 connect");
            SelfCheckAssert.True(holder[0].FileService == null, "FileService after a failed PS4 connect");
            SelfCheckAssert.True(holder[0].WebManInstalled == false, "WebManInstalled after a failed PS4 connect");
            SelfCheckAssert.True(clock.ElapsedMilliseconds < 5000, "failed PS4 connect took " + clock.ElapsedMilliseconds + " ms");

            SelfCheckAssert.True(statuses.Count >= 1, "no status line was reported for the failed PS4 connect");
            bool sawOldText = false;
            foreach (string text in statuses)
            {
                SelfCheckAssert.True(text == null || text.IndexOf(PasswordSentinel, StringComparison.Ordinal) < 0, "a status line contains the password");
                if (text == UnableToConnectText)
                {
                    sawOldText = true;
                }
            }
            SelfCheckAssert.True(sawOldText, "the failed PS4 connect did not report \"" + UnableToConnectText + "\"");
        }

        // (5) A PS4 profile sends no webMAN request. The FTP connect cannot succeed here, so the only webMAN code that could run
        // is the PS3 branch, which a PS4 must never reach. A positive control first shows that the fake counts a webMAN
        // request sent by the existing helper, so zero means "none sent" and not "the fake is not listening".
        private static void NoWebManRequestOnPs4()
        {
            FakeConsoleServer control = new FakeConsoleServer();
            control.Start();
            try
            {
                WebManExtensions.IsWebManInstalled(control.Address);
                SelfCheckAssert.True(control.Targets().Count >= 1, "the fake did not count a direct webMAN request (fake not working)");
            }
            finally
            {
                control.Stop();
            }

            FakeConsoleServer server = new FakeConsoleServer();
            server.Start();
            WebManConsoleConnection[] holder = new WebManConsoleConnection[1];
            try
            {
                ConsoleProfile profile = new ConsoleProfile
                {
                    Name = "PS4 test",
                    Platform = ArisenStudio.Platform.PS4,
                    Address = server.Address,
                    UseDefaultLogin = true
                };

                // The result is not asserted: the host "127.0.0.1:port" is not a plain FTP host, so the connect fails here, but
                // the point is the request count. Whatever the FTP outcome, a PS4 connect must not reach webMAN.
                ConnectPs4Off(ClosedPort(), profile, holder);
                SelfCheckAssert.Equal(0, server.Targets().Count, "webMAN requests sent for a PS4 profile");
            }
            finally
            {
                if (holder[0] != null)
                {
                    holder[0].Disconnect();
                }
                server.Stop();
            }
        }

        // Builds a connection whose PS4 settings point at ftpPort (a closed port in every check that calls this), and calls
        // ConnectAsync on a worker thread with no SynchronizationContext, so status updates are raised inline. Waits at most
        // 10 s. The connection is returned through holder[0].
        private static bool ConnectPs4Off(int ftpPort, ConsoleProfile profile, WebManConsoleConnection[] holder)
        {
            Task<bool> call = Task.Run(() =>
            {
                holder[0] = new WebManConsoleConnection(null, new Ps3FtpSession(), FtpSessionSettings.Ps4.WithControlPort(ftpPort));
                return holder[0].ConnectAsync(profile);
            });

            if (!call.Wait(10000))
            {
                throw new SelfCheckFailure("ConnectAsync did not return within 10 s");
            }

            return call.Result;
        }

        // Returns a loopback port that was just released, so nothing is listening there.
        private static int ClosedPort()
        {
            TcpListener probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }
    }
}
#endif

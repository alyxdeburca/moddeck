#if SELFCHECK
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using FluentFTP;
using ArisenStudio.Models.Resources;
using ArisenStudio.Runtime;
using ArisenStudio.Services.Adapters;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for the PS3 connect path: <see cref="Ps3FtpSession" /> (client settings) and
    /// <see cref="WebManConsoleConnection" /> (refusal, failure, disconnect). Loopback only: 127.0.0.1, and ports that
    /// were just released so nothing listens on them. 192.0.2.1 (TEST-NET-1) is used only where no socket is opened.
    /// The reused <see cref="FakeConsoleServer" /> (FakeConsoleServerChecks.cs) answers the webMAN side. A canned loopback
    /// FTP responder answers 530 to the login, for the password check.
    /// Not covered: a successful FTP login and the webMAN check after it. That needs an FTP responder that answers 230,
    /// and a real PS3 is needed to call it done (unverified: needs hardware).
    /// Not compiled or run when written.
    /// </summary>
    internal static class Ps3ConnectionChecks
    {
        // A password that must never appear in a status line.
        private const string PasswordSentinel = "pw-sentinel-7319";

        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("Ps3Connect.FtpClient.MatchesOldConnectConsole", FtpClientMatchesOldConnect));
            cases.Add(new SelfCheckCase("Ps3Connect.RefusesNonPs3.NoRequest", RefusesNonPs3NoRequest));
            cases.Add(new SelfCheckCase("Ps3Connect.FtpRefused.FailsFastNoState", FtpRefusedFailsFast));
            cases.Add(new SelfCheckCase("Ps3Connect.Failure.NoPasswordInStatus", FailureHasNoPassword));
            cases.Add(new SelfCheckCase("Ps3Connect.Disconnect.SafeWhenNotConnected", DisconnectSafeWhenNotConnected));
        }

        // (1) The client has the old PS3 settings (old MainWindow.cs:1120-1136). Building it opens no socket.
        private static void FtpClientMatchesOldConnect()
        {
            Ps3FtpSession session = new Ps3FtpSession();

            ConsoleProfile defaultLogin = new ConsoleProfile
            {
                Name = "PS3 test",
                Platform = ArisenStudio.Platform.PS3,
                Address = "192.0.2.1",
                UseDefaultLogin = true
            };
            using (AsyncFtpClient client = session.CreateClient(defaultLogin, "192.0.2.1"))
            {
                SelfCheckAssert.Equal("192.0.2.1", client.Host, "Host");
                SelfCheckAssert.Equal(21, client.Port, "control port");
                SelfCheckAssert.Equal("anonymous", client.Credentials.UserName, "default login user");
                SelfCheckAssert.Equal("anonymous", client.Credentials.Password, "default login password");
                SelfCheckAssert.Equal(FtpDataConnectionType.PASV, client.Config.DataConnectionType, "data connection type");
                SelfCheckAssert.True(client.Config.SocketKeepAlive, "SocketKeepAlive");
                SelfCheckAssert.Equal(90000, client.Config.ReadTimeout, "ReadTimeout");
                SelfCheckAssert.Equal(90000, client.Config.ConnectTimeout, "ConnectTimeout");
                SelfCheckAssert.Equal(90000, client.Config.DataConnectionConnectTimeout, "DataConnectionConnectTimeout");
                SelfCheckAssert.Equal(90000, client.Config.DataConnectionReadTimeout, "DataConnectionReadTimeout");
            }

            ConsoleProfile ownLogin = new ConsoleProfile
            {
                Name = "PS3 test",
                Platform = ArisenStudio.Platform.PS3,
                Address = "192.0.2.1",
                UseDefaultLogin = false,
                Username = "tester",
                Password = PasswordSentinel
            };
            using (AsyncFtpClient client = session.CreateClient(ownLogin, "192.0.2.1"))
            {
                SelfCheckAssert.Equal("tester", client.Credentials.UserName, "own login user");
            }
        }

        // (2) A non-PS3 profile is refused before any request. The fake webMAN sees nothing.
        private static void RefusesNonPs3NoRequest()
        {
            FakeConsoleServer server = new FakeConsoleServer();
            server.Start();
            try
            {
                ConsoleProfile xbox = new ConsoleProfile
                {
                    Name = "Xbox test",
                    Platform = ArisenStudio.Platform.XBOX360,
                    Address = server.Address
                };

                WebManConsoleConnection[] holder = new WebManConsoleConnection[1];
                bool ok = ConnectOffUi(new Ps3FtpSession(), xbox, holder);

                SelfCheckAssert.True(!ok, "ConnectAsync returned true for a non-PS3 profile");
                SelfCheckAssert.Equal(0, server.Targets().Count, "requests sent for a non-PS3 profile");
                SelfCheckAssert.True(!holder[0].IsConnected, "IsConnected after a refused non-PS3 connect");
                SelfCheckAssert.True(holder[0].FileService == null, "FileService after a refused non-PS3 connect");
            }
            finally
            {
                server.Stop();
            }
        }

        // (3) Nothing listens on the FTP port. The connect fails quickly, and the connection keeps no state.
        // The address is 127.0.0.1 and the port was just released, so no real host is contacted.
        private static void FtpRefusedFailsFast()
        {
            int port = ClosedPort();
            ConsoleProfile profile = new ConsoleProfile
            {
                Name = "PS3 test",
                Platform = ArisenStudio.Platform.PS3,
                Address = "127.0.0.1",
                UseDefaultLogin = true
            };

            WebManConsoleConnection[] holder = new WebManConsoleConnection[1];
            Stopwatch clock = Stopwatch.StartNew();
            bool ok = ConnectOffUi(new Ps3FtpSession(port), profile, holder);
            clock.Stop();

            SelfCheckAssert.True(!ok, "ConnectAsync returned true with nothing listening on the FTP port");
            SelfCheckAssert.True(!holder[0].IsConnected, "IsConnected after a failed FTP connect");
            SelfCheckAssert.True(holder[0].Profile == null, "Profile after a failed FTP connect");
            SelfCheckAssert.True(holder[0].FileService == null, "FileService after a failed FTP connect");
            SelfCheckAssert.True(clock.ElapsedMilliseconds < 5000, "failed FTP connect took " + clock.ElapsedMilliseconds + " ms");
        }

        // (4) A login the server refuses with 530. The canned loopback FTP server (ServeRefusedLogins) records every command
        // line it receives. The check proves that the password reached the server, so the login path ran, and that no status
        // line and no log line contains it. The listener uses port 0, so nothing else on the machine is contacted.
        private static void FailureHasNoPassword()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            List<string> received = new List<string>();
            Task.Run(() => ServeRefusedLogins(listener, received));

            List<string> statuses = new List<string>();
            List<string> logs = new List<string>();
            EventHandler<StatusEventArgs> capture = delegate (object sender, StatusEventArgs e)
            {
                statuses.Add(e.Status);
            };
            Action<Exception, string> previousLogger = AppHost.Logger;
            Action<Exception, string> logCapture = delegate (Exception ex, string message)
            {
                logs.Add(message + " " + (ex == null ? string.Empty : ex.Message));
                if (previousLogger != null)
                {
                    previousLogger(ex, message);
                }
            };

            try
            {
                int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                ConsoleProfile profile = new ConsoleProfile
                {
                    Name = "PS3 test",
                    Platform = ArisenStudio.Platform.PS3,
                    Address = "127.0.0.1",
                    UseDefaultLogin = false,
                    Username = "tester",
                    Password = PasswordSentinel
                };

                AppHost.Logger = logCapture;
                AppHost.StatusChanged += capture;
                bool ok;
                try
                {
                    // A short timeout: the PS3 AutoConnect waits one full timeout against a server that refuses the login (about 90 s at the product value).
                    FtpSessionSettings quick = new FtpSessionSettings(port, FtpLoginRule.ProfileOrAnonymous, FtpConnectCall.AutoConnect, 1000);
                    ok = ConnectOffUi(new Ps3FtpSession(quick), profile, new WebManConsoleConnection[1]);
                }
                finally
                {
                    AppHost.StatusChanged -= capture;
                    AppHost.Logger = previousLogger;
                }

                SelfCheckAssert.True(!ok, "ConnectAsync returned true for a refused login");

                lock (received)
                {
                    SelfCheckAssert.True(received.Contains("PASS " + PasswordSentinel), "the password was not sent to the server, so the login path did not run");
                }

                SelfCheckAssert.True(statuses.Count >= 1, "no status line was reported for the refused login");
                foreach (string text in statuses)
                {
                    SelfCheckAssert.True(text == null || text.IndexOf(PasswordSentinel, StringComparison.Ordinal) < 0, "a status line contains the password");
                }

                SelfCheckAssert.True(logs.Count >= 1, "no log line was written for the refused login");
                foreach (string text in logs)
                {
                    SelfCheckAssert.True(text == null || text.IndexOf(PasswordSentinel, StringComparison.Ordinal) < 0, "a log line contains the password");
                }
            }
            finally
            {
                listener.Stop();
            }
        }

        // Accepts loopback connections until the check stops the listener. Each connection gets the same answers: 220 to
        // start, 331 to USER, and 530 to anything else. Every command line is added to received.
        private static void ServeRefusedLogins(TcpListener listener, List<string> received)
        {
            try
            {
                while (true)
                {
                    using (TcpClient client = listener.AcceptTcpClient())
                    {
                        ServeOneRefusedLogin(client, received);
                    }
                }
            }
            catch (SocketException)
            {
                // The check stopped the listener.
            }
            catch (ObjectDisposedException)
            {
                // The check stopped the listener.
            }
        }

        private static void ServeOneRefusedLogin(TcpClient client, List<string> received)
        {
            try
            {
                NetworkStream stream = client.GetStream();
                SendLine(stream, "220 Canned test server.");

                StreamReader reader = new StreamReader(stream, Encoding.ASCII);
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    lock (received)
                    {
                        received.Add(line);
                    }

                    if (line.StartsWith("USER ", StringComparison.OrdinalIgnoreCase))
                    {
                        SendLine(stream, "331 Password required.");
                        continue;
                    }

                    SendLine(stream, "530 Login incorrect.");
                    if (line.StartsWith("PASS ", StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }
                }
            }
            catch (IOException)
            {
                // The client closed the connection, as it does after a refused login.
            }
        }

        private static void SendLine(NetworkStream stream, string text)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(text + "\r\n");
            stream.Write(bytes, 0, bytes.Length);
        }

        // (5) Disconnect with nothing connected does nothing, twice, and leaves no state behind.
        private static void DisconnectSafeWhenNotConnected()
        {
            RunOffUi(delegate
            {
                WebManConsoleConnection connection = new WebManConsoleConnection(null, new Ps3FtpSession());
                connection.Disconnect();
                connection.Disconnect();

                SelfCheckAssert.True(!connection.IsConnected, "IsConnected after Disconnect with nothing connected");
                SelfCheckAssert.True(connection.Profile == null, "Profile after Disconnect with nothing connected");
                SelfCheckAssert.True(!connection.WebManInstalled, "WebManInstalled after Disconnect with nothing connected");
                SelfCheckAssert.True(connection.FileService == null, "FileService after Disconnect with nothing connected");
            });
        }

        // Builds the connection and calls ConnectAsync on a worker thread with no SynchronizationContext, so that status
        // updates are raised inline and not posted to the runner thread. Waits at most 10 s. The connection is returned
        // through holder[0].
        private static bool ConnectOffUi(Ps3FtpSession session, ConsoleProfile profile, WebManConsoleConnection[] holder)
        {
            Task<bool> call = Task.Run(() =>
            {
                holder[0] = new WebManConsoleConnection(null, session);
                return holder[0].ConnectAsync(profile);
            });

            if (!call.Wait(10000))
            {
                throw new SelfCheckFailure("ConnectAsync did not return within 10 s");
            }

            return call.Result;
        }

        // Runs a body on a worker thread with no SynchronizationContext, and rethrows its failure.
        private static void RunOffUi(Action body)
        {
            Task run = Task.Run(body);
            try
            {
                if (!run.Wait(5000))
                {
                    throw new SelfCheckFailure("the check body did not finish within 5 s");
                }
            }
            catch (AggregateException ex)
            {
                throw ex.InnerException ?? ex;
            }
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

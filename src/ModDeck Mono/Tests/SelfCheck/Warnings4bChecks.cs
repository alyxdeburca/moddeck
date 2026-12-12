#if SELFCHECK
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using ArisenStudio.Forms.Tools;
using ArisenStudio.Runtime.Startup;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Warnings wave 4b: ShowWarning (D-178), the tri-state server status (D-63) and the 15 s startup timeout (Q-011).
    /// Pure checks: the flag is set and restored by each check, no dialog is shown and nothing touches the network.
    /// </summary>
    internal static class Warnings4bChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("Warnings4b.ShowWarningNonBlocking", ShowWarningNonBlocking));
            cases.Add(new SelfCheckCase("Warnings4b.StartupStatusTimeout15s", StartupStatusTimeout15s));
            cases.Add(new SelfCheckCase("Warnings4b.ServerStatusGate", ServerStatusGate));
            cases.Add(new SelfCheckCase("Warnings4b.StartupStatus.Http500IsUnreachable", Http500IsUnreachable));
            cases.Add(new SelfCheckCase("Warnings4b.StartupStatus.TimeoutIsUnreachable", TimeoutIsUnreachable));
            cases.Add(new SelfCheckCase("Warnings4b.StartupStatus.UpAndMaintenanceBodies", UpAndMaintenanceBodies));
        }

        private static void ShowWarningNonBlocking()
        {
            bool saved = ToolFormSupport.NonBlockingErrors;
            TextWriter savedOut = Console.Out;
            StringWriter writer = new StringWriter();
            try
            {
                ToolFormSupport.NonBlockingErrors = true;
                Console.SetOut(writer);
                ToolFormSupport.ShowWarning(null, "Title", "Message");
            }
            finally
            {
                Console.SetOut(savedOut);
                ToolFormSupport.NonBlockingErrors = saved;
            }

            SelfCheckAssert.Equal("TOOL-NOTICE: Title: Message", writer.ToString().TrimEnd('\r', '\n'), "ShowWarning in non-blocking mode writes one notice line");
        }

        private static void StartupStatusTimeout15s()
        {
            SelfCheckAssert.Equal(TimeSpan.FromSeconds(15), StartupStatusCheck.DefaultTimeout, "the startup status check default timeout (Q-011)");
        }

        // Only an explicit maintenance signal may request exit (D-63). The call-site expression is the one in OnShellShownStartup.
        private static void ServerStatusGate()
        {
            SelfCheckAssert.True(ServerStatus.Up != ServerStatus.Maintenance && ServerStatus.Maintenance != ServerStatus.Unreachable
                && ServerStatus.Up != ServerStatus.Unreachable, "ServerStatus members must be distinct");

            ServerStatus unreachable = ServerStatus.Unreachable;
            MaintenanceDecision offline = MaintenanceGate.Decide(true, unreachable != ServerStatus.Maintenance);
            SelfCheckAssert.True(!offline.RequestExit && !offline.ShowMaintenanceMessage, "an unreachable server must not show maintenance or exit");

            ServerStatus maintenance = ServerStatus.Maintenance;
            MaintenanceDecision down = MaintenanceGate.Decide(true, maintenance != ServerStatus.Maintenance);
            SelfCheckAssert.True(down.RequestExit && down.ShowMaintenanceMessage, "an explicit maintenance signal must show the message and request exit");
        }

        private static void Http500IsUnreachable()
        {
            ServerStatus status = RunWithLoopbackServer("HTTP/1.1 500 Internal Server Error\r\nContent-Length: 5\r\nConnection: close\r\n\r\nError", TimeSpan.FromSeconds(5));
            SelfCheckAssert.Equal(ServerStatus.Unreachable, status, "HTTP 500 must be Unreachable (D-63)");
        }

        private static void TimeoutIsUnreachable()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                ServerStatus status = StartupStatusCheck.GetStatusAsync("http://127.0.0.1:" + port + "/status", TimeSpan.FromMilliseconds(200)).GetAwaiter().GetResult();
                SelfCheckAssert.Equal(ServerStatus.Unreachable, status, "timeout must be Unreachable (D-62)");
            }
            finally
            {
                listener.Stop();
            }
        }

        private static void UpAndMaintenanceBodies()
        {
            ServerStatus up = RunWithLoopbackServer("HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nOK", TimeSpan.FromSeconds(5));
            SelfCheckAssert.Equal(ServerStatus.Up, up, "200 OK body must be Up");

            ServerStatus maint = RunWithLoopbackServer("HTTP/1.1 200 OK\r\nContent-Length: 11\r\nConnection: close\r\n\r\nMAINTENANCE", TimeSpan.FromSeconds(5));
            SelfCheckAssert.Equal(ServerStatus.Maintenance, maint, "200 non-OK body must be Maintenance");
        }

        private static ServerStatus RunWithLoopbackServer(string rawResponse, TimeSpan timeout)
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            Thread serverThread = new Thread(() =>{
                try
                {
                    using (TcpClient client = listener.AcceptTcpClient())
                    {
                        byte[] buf = new byte[1024];
                        NetworkStream stream = client.GetStream();
                        stream.ReadTimeout = 2000;
                        try { _ = stream.Read(buf, 0, buf.Length); } catch (Exception) { }
                        byte[] data = Encoding.ASCII.GetBytes(rawResponse);
                        stream.Write(data, 0, data.Length);
                        stream.Flush();
                    }
                }
                catch (Exception)
                {
                }
            });
            serverThread.IsBackground = true;
            serverThread.Start();
            try
            {
                int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                return StartupStatusCheck.GetStatusAsync("http://127.0.0.1:" + port + "/status", timeout).GetAwaiter().GetResult();
            }
            finally
            {
                listener.Stop();
            }
        }
    }
}
#endif

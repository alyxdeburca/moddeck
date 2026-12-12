#if SELFCHECK
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ArisenStudio.Models.Resources;
using ArisenStudio.Services;
using ArisenStudio.Services.Adapters;
using ArisenStudio.Shell;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for the webMAN game mounts (BD, ISO, PSN). Two parts:
    /// (1) the pure builder <see cref="WebManMountUrls" />: exact commands, and refusals for bad paths and bad hosts;
    /// (2) the connection path <see cref="WebManConsoleConnection.RunCommandAsync" /> against the loopback
    /// <see cref="FakeConsoleServer" />: the exact request target for each mount, and no request at all when the
    /// connection is not connected, the profile is not PS3, or the path is refused.
    /// The connected state comes from <c>MarkConnectedForSelfCheck</c>, so no FTP login is attempted. Loopback only (127.0.0.1).
    /// The fake records the request target (path and query); the method and version are not recorded.
    /// Not compiled or run when written. Real console behaviour: unverified: needs hardware.
    /// </summary>
    internal static class Ps3MountCommandChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("Ps3Mount.Bd.BuildsEncodedCommand", BdBuildsEncodedCommand));
            cases.Add(new SelfCheckCase("Ps3Mount.Iso.BuildsEncodedCommand", IsoBuildsEncodedCommand));
            cases.Add(new SelfCheckCase("Ps3Mount.Psn.BuildsEncodedCommand", PsnBuildsEncodedCommand));
            cases.Add(new SelfCheckCase("Ps3Mount.Refuses.BadPaths", RefusesBadPaths));
            cases.Add(new SelfCheckCase("Ps3Mount.Refuses.BadHosts", RefusesBadHosts));
            cases.Add(new SelfCheckCase("Ps3Mount.Bd.ExactRequestTarget", BdExactRequestTarget));
            cases.Add(new SelfCheckCase("Ps3Mount.Iso.ExactRequestTarget", IsoExactRequestTarget));
            cases.Add(new SelfCheckCase("Ps3Mount.Psn.ExactRequestTarget", PsnExactRequestTarget));
            cases.Add(new SelfCheckCase("Ps3Mount.NotConnected.SendsNothing", NotConnectedSendsNothing));
            cases.Add(new SelfCheckCase("Ps3Mount.NonPs3.SendsNothing", NonPs3SendsNothing));
            cases.Add(new SelfCheckCase("Ps3Mount.RefusedPath.SendsNothing", RefusedPathSendsNothing));
        }

        // (1a) Exact commands for each kind. Host is the profile address as stored.
        private static void BdBuildsEncodedCommand()
        {
            string host;
            string command;
            string reason;

            bool ok = WebManMountUrls.TryBuildMount(WebManMountUrls.GameKind.Bd, "127.0.0.1:9", "/dev_hdd0/GAMES/Game Name [X]", out host, out command, out reason);
            SelfCheckAssert.True(ok, "BD mount refused: " + reason);
            SelfCheckAssert.Equal("127.0.0.1:9", host, "BD host");
            SelfCheckAssert.Equal("mount_ps3//dev_hdd0/GAMES/Game%20Name%20%5BX%5D", command, "BD command");

            ok = WebManMountUrls.TryBuildMount(WebManMountUrls.GameKind.Bd, "127.0.0.1:9", "/dev_usb000/GAMEZ/A", out host, out command, out reason);
            SelfCheckAssert.True(ok, "BD mount on USB refused: " + reason);
            SelfCheckAssert.Equal("mount_ps3//dev_usb000/GAMEZ/A", command, "BD USB command");
        }

        private static void IsoBuildsEncodedCommand()
        {
            string host;
            string command;
            string reason;

            bool ok = WebManMountUrls.TryBuildMount(WebManMountUrls.GameKind.Iso, "127.0.0.1:9", "/dev_hdd0/PS3ISO/Game.iso", out host, out command, out reason);
            SelfCheckAssert.True(ok, "ISO mount refused: " + reason);
            SelfCheckAssert.Equal("mount_ps3//dev_hdd0/PS3ISO/Game.iso", command, "ISO command");
        }

        private static void PsnBuildsEncodedCommand()
        {
            string host;
            string command;
            string reason;

            bool ok = WebManMountUrls.TryBuildMount(WebManMountUrls.GameKind.Psn, "127.0.0.1:9", "/dev_usb001/GAMEI/NPUB30001", out host, out command, out reason);
            SelfCheckAssert.True(ok, "PSN mount refused: " + reason);
            SelfCheckAssert.Equal("mount_ps3//dev_usb001/GAMEI/NPUB30001", command, "PSN command");
        }

        // (1b) Each path is refused for the BD kind: no library, wrong library, traversal, empty name, control characters,
        // a backslash, a missing leading slash, or a nested path.
        private static void RefusesBadPaths()
        {
            string[] paths =
            {
                null,
                string.Empty,
                "dev_hdd0/GAMES/x",
                "/dev_hdd0/GAMES/",
                "/dev_hdd0/GAMES/..",
                "/dev_hdd0/GAMES/.",
                "/dev_hdd0/GAMES/../PS3ISO/x",
                "/dev_hdd0/GAMES/a/b",
                "/dev_hdd0/GAMES/a\\b",
                "/dev_hdd0/GAMES/a\nb",
                "/dev_hdd0/GAMES/a\u0001b",
                "/dev_hdd0/GAMES/x\u007F",
                "/dev_hdd0/PS3ISO/x",
                "/dev_hdd0//GAMES/x",
                "/etc/passwd"
            };

            foreach (string path in paths)
            {
                string host;
                string command;
                string reason;
                bool ok = WebManMountUrls.TryBuildMount(WebManMountUrls.GameKind.Bd, "127.0.0.1:9", path, out host, out command, out reason);
                SelfCheckAssert.True(!ok, "a bad BD path was accepted: [" + path + "] -> " + command);
            }
        }

        // (1c) Each host is refused: a scheme, a path, a query, a user part, a space, a bad port, IPv6, and an empty address.
        private static void RefusesBadHosts()
        {
            string[] addresses =
            {
                null,
                string.Empty,
                " 127.0.0.1",
                "127.0.0.1 ",
                "http://127.0.0.1",
                "127.0.0.1/x",
                "user@127.0.0.1",
                "127.0.0.1?x=1",
                "127.0.0.1#x",
                "127.0.0.1:",
                "127.0.0.1:0",
                "127.0.0.1:99999",
                "127.0.0.1:0x9",
                "::1",
                ":9"
            };

            foreach (string address in addresses)
            {
                string host;
                string command;
                string reason;
                bool ok = WebManMountUrls.TryBuildMount(WebManMountUrls.GameKind.Bd, address, "/dev_hdd0/GAMES/x", out host, out command, out reason);
                SelfCheckAssert.True(!ok, "a bad console address was accepted: [" + address + "]");
            }
        }

        // (2a) The connected BD mount sends exactly one request, with the encoded target.
        private static void BdExactRequestTarget()
        {
            FakeConsoleServer server = new FakeConsoleServer();
            server.Start();
            try
            {
                WebManConsoleConnection connection = ConnectedTo(server);
                bool sent = RunOffUi(connection, RibbonCommandIds.ToolsPsGamesMountBd, "/dev_hdd0/GAMES/Game Name");

                SelfCheckAssert.True(sent, "RunCommandAsync returned false for a connected BD mount");
                List<string> targets = server.Targets();
                SelfCheckAssert.Equal(1, targets.Count, "request count after BD mount");
                SelfCheckAssert.Equal("/mount_ps3//dev_hdd0/GAMES/Game%20Name", targets[0], "BD mount request target");
            }
            finally
            {
                server.Stop();
            }
        }

        // (2b) The connected ISO mount.
        private static void IsoExactRequestTarget()
        {
            FakeConsoleServer server = new FakeConsoleServer();
            server.Start();
            try
            {
                WebManConsoleConnection connection = ConnectedTo(server);
                bool sent = RunOffUi(connection, RibbonCommandIds.ToolsPsGamesMountIso, "/dev_hdd0/PS3ISO/Game.iso");

                SelfCheckAssert.True(sent, "RunCommandAsync returned false for a connected ISO mount");
                List<string> targets = server.Targets();
                SelfCheckAssert.Equal(1, targets.Count, "request count after ISO mount");
                SelfCheckAssert.Equal("/mount_ps3//dev_hdd0/PS3ISO/Game.iso", targets[0], "ISO mount request target");
            }
            finally
            {
                server.Stop();
            }
        }

        // (2c) The connected PSN mount, from a USB port.
        private static void PsnExactRequestTarget()
        {
            FakeConsoleServer server = new FakeConsoleServer();
            server.Start();
            try
            {
                WebManConsoleConnection connection = ConnectedTo(server);
                bool sent = RunOffUi(connection, RibbonCommandIds.ToolsPsGamesMountPsn, "/dev_usb001/GAMEI/NPUB30001");

                SelfCheckAssert.True(sent, "RunCommandAsync returned false for a connected PSN mount");
                List<string> targets = server.Targets();
                SelfCheckAssert.Equal(1, targets.Count, "request count after PSN mount");
                SelfCheckAssert.Equal("/mount_ps3//dev_usb001/GAMEI/NPUB30001", targets[0], "PSN mount request target");
            }
            finally
            {
                server.Stop();
            }
        }

        // (3a) Not connected: no profile, so no request, for each of the three mount ids.
        private static void NotConnectedSendsNothing()
        {
            FakeConsoleServer server = new FakeConsoleServer();
            server.Start();
            try
            {
                string[] ids =
                {
                    RibbonCommandIds.ToolsPsGamesMountBd,
                    RibbonCommandIds.ToolsPsGamesMountIso,
                    RibbonCommandIds.ToolsPsGamesMountPsn
                };

                foreach (string id in ids)
                {
                    WebManConsoleConnection connection = new WebManConsoleConnection(server.Address, new Ps3FtpSession());
                    bool sent = RunOffUi(connection, id, "/dev_hdd0/GAMES/Game Name");
                    SelfCheckAssert.True(!sent, "a mount was reported sent while not connected: " + id);
                }

                SelfCheckAssert.Equal(0, server.Targets().Count, "requests sent while not connected");
            }
            finally
            {
                server.Stop();
            }
        }

        // (3b) Connected to a profile that is not PS3: the defence in depth check refuses it, with no request.
        private static void NonPs3SendsNothing()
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

                WebManConsoleConnection connection = new WebManConsoleConnection(null, new Ps3FtpSession());
                connection.MarkConnectedForSelfCheck(xbox);

                bool sent = RunOffUi(connection, RibbonCommandIds.ToolsPsGamesMountIso, "/dev_hdd0/PS3ISO/Game.iso");
                SelfCheckAssert.True(!sent, "a mount was reported sent for a non-PS3 profile");
                SelfCheckAssert.Equal(0, server.Targets().Count, "requests sent for a non-PS3 profile");
            }
            finally
            {
                server.Stop();
            }
        }

        // (3c) Connected PS3, but the path is refused (traversal into another library): no request.
        private static void RefusedPathSendsNothing()
        {
            FakeConsoleServer server = new FakeConsoleServer();
            server.Start();
            try
            {
                WebManConsoleConnection connection = ConnectedTo(server);
                bool sent = RunOffUi(connection, RibbonCommandIds.ToolsPsGamesMountBd, "/dev_hdd0/GAMES/../PS3ISO/x");

                SelfCheckAssert.True(!sent, "a refused BD path was reported sent");
                SelfCheckAssert.Equal(0, server.Targets().Count, "requests sent for a refused path");
            }
            finally
            {
                server.Stop();
            }
        }

        // A connection marked connected to a PS3 profile at the fake's address. No FTP and no webMAN check run.
        private static WebManConsoleConnection ConnectedTo(FakeConsoleServer server)
        {
            ConsoleProfile ps3 = new ConsoleProfile
            {
                Name = "PS3 test",
                Platform = ArisenStudio.Platform.PS3,
                Address = server.Address
            };

            WebManConsoleConnection connection = new WebManConsoleConnection(null, new Ps3FtpSession());
            connection.MarkConnectedForSelfCheck(ps3);
            return connection;
        }

        // Runs RunCommandAsync on the thread pool (no SynchronizationContext) and waits at most 4 s. Same reason as
        // FakeConsoleServerChecks.GetGameOffThread: a blocking wait on the runner thread could deadlock.
        private static bool RunOffUi(WebManConsoleConnection connection, string commandId, string argument)
        {
            Task<bool> call = Task.Run<bool>(() => connection.RunCommandAsync(commandId, argument));
            if (!call.Wait(4000))
            {
                throw new SelfCheckFailure("RunCommandAsync did not return within 4 s for " + commandId);
            }

            return call.Result;
        }
    }
}
#endif

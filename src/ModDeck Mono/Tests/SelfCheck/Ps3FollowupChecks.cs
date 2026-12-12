#if SELFCHECK
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using FluentFTP;
using ArisenStudio.Models.Resources;
using ArisenStudio.Runtime;
using ArisenStudio.Services;
using ArisenStudio.Services.Adapters;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for the connect follow-ups: the read-only webMAN probe and the popup gate (<see cref="Ps3WebManPresence" />),
    /// and the FTP download hook a connection registers on connect and clears on disconnect
    /// (<see cref="WebManConsoleConnection.ReleaseFtpDownloadHook" />). Loopback only (127.0.0.1). The probe checks reuse
    /// <see cref="FakeConsoleServer" /> (FakeConsoleServerChecks.cs). The gate checks use recording delegates and open no socket.
    /// Not covered: a real PS3, and a full connect (it needs an FTP login; unverified: needs hardware).
    /// Not compiled or run when written.
    /// </summary>
    internal static class Ps3FollowupChecks
    {
        private const int ProbeTimeoutMilliseconds = 3000;
        private const int ProbeWaitMilliseconds = 10000;

        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("Ps3Presence.Gate.NoProfileNoPopup", GateNoProfileNoPopup));
            cases.Add(new SelfCheckCase("Ps3Presence.Gate.NotConnectedNoPopup", GateNotConnectedNoPopup));
            cases.Add(new SelfCheckCase("Ps3Presence.Gate.OtherConsoleNoPopup", GateOtherConsoleNoPopup));
            cases.Add(new SelfCheckCase("Ps3Presence.Gate.XboxNoPopup", GateXboxNoPopup));
            cases.Add(new SelfCheckCase("Ps3Presence.Gate.WebManAbsentNoPopup", GateWebManAbsentNoPopup));
            cases.Add(new SelfCheckCase("Ps3Presence.Gate.SameConsoleWebManPopup", GateSameConsoleWebManPopup));
            cases.Add(new SelfCheckCase("Ps3Presence.Probe.ClosedPortIsFalse", ProbeClosedPortIsFalse));
            cases.Add(new SelfCheckCase("Ps3Presence.Probe.FakeAnswerIsTrueAndReadOnly", ProbeFakeAnswerIsTrueAndReadOnly));
            cases.Add(new SelfCheckCase("Ps3Presence.FtpHook.ReleasesOnlyItsOwner", FtpHookReleasesOnlyItsOwner));
        }

        private static ConsoleProfile Profile(Platform platform, string address)
        {
            return new ConsoleProfile { Platform = platform, Address = address };
        }

        // (1) No profile at all: no popup.
        private static void GateNoProfileNoPopup()
        {
            Func<ConsoleProfile, bool> gate = Ps3WebManPresence.CreatePopupGate(delegate { return null; }, delegate { return true; });

            SelfCheckAssert.True(!gate(null), "a null profile got a popup");
        }

        // (2) Not connected: no popup, and the webMAN flag is not read at all.
        private static void GateNotConnectedNoPopup()
        {
            int reads = 0;
            Func<ConsoleProfile, bool> gate = Ps3WebManPresence.CreatePopupGate(delegate { return null; }, delegate { reads++; return true; });

            SelfCheckAssert.True(!gate(Profile(ArisenStudio.Platform.PS3, "192.0.2.10")), "a profile that is not connected got a popup");
            SelfCheckAssert.Equal(0, reads, "the webMAN flag was read while nothing was connected");
        }

        // (3) A PS3 profile at another address than the connected console: no popup.
        private static void GateOtherConsoleNoPopup()
        {
            ConsoleProfile connected = Profile(ArisenStudio.Platform.PS3, "192.0.2.10");
            Func<ConsoleProfile, bool> gate = Ps3WebManPresence.CreatePopupGate(delegate { return connected; }, delegate { return true; });

            SelfCheckAssert.True(!gate(Profile(ArisenStudio.Platform.PS3, "192.0.2.99")), "a different console got a popup");
        }

        // (4) An Xbox 360 profile at the connected address: no popup (webMAN is PS3 only).
        private static void GateXboxNoPopup()
        {
            ConsoleProfile connected = Profile(ArisenStudio.Platform.PS3, "192.0.2.10");
            Func<ConsoleProfile, bool> gate = Ps3WebManPresence.CreatePopupGate(delegate { return connected; }, delegate { return true; });

            SelfCheckAssert.True(!gate(Profile(ArisenStudio.Platform.XBOX360, "192.0.2.10")), "an Xbox profile got a webMAN popup");
        }

        // (5) Connected PS3, but the connection recorded that webMAN did not answer: no popup.
        private static void GateWebManAbsentNoPopup()
        {
            ConsoleProfile connected = Profile(ArisenStudio.Platform.PS3, "192.0.2.10");
            Func<ConsoleProfile, bool> gate = Ps3WebManPresence.CreatePopupGate(delegate { return connected; }, delegate { return false; });

            SelfCheckAssert.True(!gate(connected), "webMAN was recorded as absent but the popup gate said yes");
        }

        // (6) Connected PS3 with webMAN: a different profile object at the same address (trimmed, any case) gets the popup.
        private static void GateSameConsoleWebManPopup()
        {
            ConsoleProfile connected = Profile(ArisenStudio.Platform.PS3, "192.0.2.10");
            Func<ConsoleProfile, bool> gate = Ps3WebManPresence.CreatePopupGate(delegate { return connected; }, delegate { return true; });

            SelfCheckAssert.True(gate(Profile(ArisenStudio.Platform.PS3, " 192.0.2.10 ")), "the connected console did not get its popup");
        }

        // (7) Nothing listens on the port: the probe answers false, without throwing, well inside the wait.
        private static void ProbeClosedPortIsFalse()
        {
            Task<bool> probe = Ps3WebManPresence.ProbeAsync(ClosedLoopbackAddress(), ProbeTimeoutMilliseconds);

            SelfCheckAssert.True(probe.Wait(ProbeWaitMilliseconds), "the webMAN probe did not finish within 10 s");
            SelfCheckAssert.True(!probe.Result, "a closed port answered as webMAN installed");
        }

        // (8) The fake console answers 200 on the webMAN path: true. The probe reads that path and writes nothing (no LED request).
        private static void ProbeFakeAnswerIsTrueAndReadOnly()
        {
            FakeConsoleServer server = new FakeConsoleServer();
            server.Start();
            try
            {
                Task<bool> probe = Ps3WebManPresence.ProbeAsync(server.Address, ProbeTimeoutMilliseconds);

                SelfCheckAssert.True(probe.Wait(ProbeWaitMilliseconds), "the webMAN probe did not finish within 10 s");
                SelfCheckAssert.True(probe.Result, "the fake console answers 200 on the webMAN path, but the probe said not installed");

                List<string> targets = server.Targets();
                SelfCheckAssert.True(targets.Exists(t => t.StartsWith("/cpursx.ps3", StringComparison.Ordinal)), "the probe did not request the webMAN read path");
                SelfCheckAssert.True(!targets.Exists(t => t.IndexOf("led.", StringComparison.OrdinalIgnoreCase) >= 0), "the probe sent a console LED write");
            }
            finally
            {
                server.Stop();
            }
        }

        // (9) The FTP download hook: a registered service sets it; releasing another owner leaves it; releasing the owner clears it.
        // The static hook is saved and restored, so other checks see what they saw before.
        private static void FtpHookReleasesOnlyItsOwner()
        {
            Func<string, string, Task> saved = AppHost.FtpDownloadFile;
            try
            {
                Func<AsyncFtpClient> noClient = delegate { return null; };
                FtpService owner = new FtpService(noClient, null);
                FtpService other = new FtpService(noClient, null);

                AppHost.FtpDownloadFile = null;
                owner.RegisterWithAppHost();
                SelfCheckAssert.True(AppHost.FtpDownloadFile != null, "RegisterWithAppHost did not set the download hook");

                WebManConsoleConnection.ReleaseFtpDownloadHook(other);
                SelfCheckAssert.True(AppHost.FtpDownloadFile != null, "releasing another owner cleared the download hook");

                WebManConsoleConnection.ReleaseFtpDownloadHook(owner);
                SelfCheckAssert.True(AppHost.FtpDownloadFile == null, "releasing the owner did not clear the download hook");
            }
            finally
            {
                AppHost.FtpDownloadFile = saved;
            }
        }

        // A loopback port that was free a moment ago. Nothing listens on it when the probe runs.
        private static string ClosedLoopbackAddress()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();

            return "127.0.0.1:" + port;
        }
    }
}
#endif

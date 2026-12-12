#if SELFCHECK
using System;
using System.Collections.Generic;
using System.Diagnostics;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Checks for Services/Extra/VirtualControllerLink.cs. The launch check uses a recording start delegate, so no process
    /// starts. Registration: add <c>VirtualControllerLinkChecks.AddTo(cases);</c> to SelfCheckRunner.Run (after
    /// <c>FakeServerPs3ControlChecks.AddTo(cases);</c>), and add <c>Tests\SelfCheck\VirtualControllerLinkChecks.cs</c> and
    /// <c>Services\Extra\VirtualControllerLink.cs</c> to the csproj. Needs Services/Extra/WebLinks.cs (open-web-link draft).
    /// </summary>
    internal static class VirtualControllerLinkChecks
    {
        private const string Prefix = "VirtualController.";

        private sealed class Recorder
        {
            public readonly List<ProcessStartInfo> Calls = new List<ProcessStartInfo>();

            public void Start(ProcessStartInfo info)
            {
                Calls.Add(info);
            }
        }

        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase(Prefix + "Url.IsFixedPadPage", UrlIsFixedPadPage));
            cases.Add(new SelfCheckCase(Prefix + "Url.PassesWebLinkCheck", UrlPassesWebLinkCheck));
            cases.Add(new SelfCheckCase(Prefix + "Enable.ConnectedPs3Only", EnableConnectedPs3Only));
            cases.Add(new SelfCheckCase(Prefix + "Open.RecordingLauncher", OpenRecordingLauncher));
            cases.Add(new SelfCheckCase(Prefix + "Open.NullLauncherRefused", OpenNullLauncherRefused));
        }

        private static void UrlIsFixedPadPage()
        {
            SelfCheckAssert.Equal("http://pad.aldostools.org/pad.html", VirtualControllerLink.PadPageUrl, "pad page text");
        }

        private static void UrlPassesWebLinkCheck()
        {
            Uri uri;
            bool ok = VirtualControllerLink.TryGetUri(out uri);
            SelfCheckAssert.True(ok, "pad page refused by the link check");
            SelfCheckAssert.NotNull(uri, "pad page uri");
            SelfCheckAssert.Equal("http://pad.aldostools.org/pad.html", uri.AbsoluteUri, "pad page absolute uri");
        }

        private static void EnableConnectedPs3Only()
        {
            SelfCheckAssert.True(VirtualControllerLink.IsEnabled(true, true), "connected PS3 must enable");
            SelfCheckAssert.True(!VirtualControllerLink.IsEnabled(false, true), "disconnected PS3 must not enable");
            SelfCheckAssert.True(!VirtualControllerLink.IsEnabled(true, false), "connected non-PS3 must not enable");
            SelfCheckAssert.True(!VirtualControllerLink.IsEnabled(false, false), "disconnected non-PS3 must not enable");
        }

        private static void OpenRecordingLauncher()
        {
            Recorder recorder = new Recorder();
            WebLinks.Launcher launcher = new WebLinks.Launcher(recorder.Start);

            bool ok = VirtualControllerLink.OpenWith(launcher);

            SelfCheckAssert.True(ok, "pad page not opened through the launcher");
            SelfCheckAssert.Equal(1, recorder.Calls.Count, "start calls for the pad page");
            SelfCheckAssert.Equal("http://pad.aldostools.org/pad.html", recorder.Calls[0].FileName, "start target");
            SelfCheckAssert.True(recorder.Calls[0].UseShellExecute, "UseShellExecute must be set");
        }

        private static void OpenNullLauncherRefused()
        {
            bool threw = false;
            try
            {
                _ = VirtualControllerLink.OpenWith(null);
            }
            catch (ArgumentNullException)
            {
                threw = true;
            }

            SelfCheckAssert.True(threw, "null launcher must throw ArgumentNullException");
        }
    }
}
#endif

#if SELFCHECK
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Checks for Services/Extra/WebLinks.cs. Every launch goes through a recording start delegate, so no process starts.
    /// Filesystem use is Exists checks only: the folder check uses the temp folder root and the assembly file. Nothing is
    /// written. Registration: add <c>WebLinksChecks.AddTo(cases);</c> to SelfCheckRunner.Run, and add
    /// <c>Tests\SelfCheck\WebLinksChecks.cs</c> and <c>Services\Extra\WebLinks.cs</c> to the csproj.
    /// </summary>
    internal static class WebLinksChecks
    {
        private const string Prefix = "WebLinks.";

        private sealed class Recorder
        {
            public readonly List<ProcessStartInfo> Calls = new List<ProcessStartInfo>();
            public Exception Throws;

            public void Start(ProcessStartInfo info)
            {
                Calls.Add(info);
                if (Throws != null)
                {
                    throw Throws;
                }
            }
        }

        private static readonly string[] ValidLinks =
        {
            "https://example.com/",
            "http://example.com/a/b?c=1&d=2#frag",
            "https://127.0.0.1:8080/x",
            "https://[::1]/path",
            "https://example.com/a b"
        };

        private static readonly string[] RejectedLinks =
        {
            null,
            "",
            "file:///etc/passwd",
            "file://server/share/app.exe",
            "ftp://example.com/file",
            "mailto:someone@example.com",
            "javascript:alert(1)",
            "data:text/html,hello",
            "myapp://open",
            "steam://run/1",
            "\\\\server\\share\\app.exe",
            "//server/share",
            "relative/path",
            "/absolute/path",
            "example.com",
            "http://",
            "https:///path-only",
            "http://a@example.com/",
            "https://user:pass@example.com/",
            "https://example.com@evil.example/",
            "https://exa\u0001mple.com/",
            "https://example.com/\n",
            "https://example.com/\r\nhttps://x",
            "https://exa mple.com/",
            "   ",
            "\thttps://example.com/",
            "https://example.com/\t",
            " https://example.com/",
            "https://example.com/a\tb",
            "https://example.com\\evil",
            "https://example.com/" + new string('a', WebLinks.MaxLinkLength)
        };

        // Ordinary spaces at the ends are trimmed before the checks. Each input and the target it must open.
        private static readonly string[] TrimmedLinks =
        {
            " https://example.com/",
            "https://example.com/ ",
            "  https://example.com/a b  "
        };

        private static readonly string[] TrimmedTargets =
        {
            "https://example.com/",
            "https://example.com/",
            "https://example.com/a%20b"
        };

        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase(Prefix + "TryGetWebUri.Accepts", TryGetWebUriAccepts));
            cases.Add(new SelfCheckCase(Prefix + "TryGetWebUri.Rejects", TryGetWebUriRejects));
            cases.Add(new SelfCheckCase(Prefix + "TryGetWebUri.TrimsEdgeSpaces", TryGetWebUriTrimsEdgeSpaces));
            cases.Add(new SelfCheckCase(Prefix + "Launcher.OpenWebLink.Valid", LauncherOpenWebLinkValid));
            cases.Add(new SelfCheckCase(Prefix + "Launcher.OpenWebLink.Rejected", LauncherOpenWebLinkRejected));
            cases.Add(new SelfCheckCase(Prefix + "Launcher.OpenWebLink.StartFailure", LauncherOpenWebLinkStartFailure));
            cases.Add(new SelfCheckCase(Prefix + "Launcher.OpenFolder.ExistingDirectory", LauncherOpenFolderDirectory));
            cases.Add(new SelfCheckCase(Prefix + "Launcher.OpenFolder.Rejected", LauncherOpenFolderRejected));
            cases.Add(new SelfCheckCase(Prefix + "Launcher.NoShellString", LauncherNoShellString));
        }

        private static void TryGetWebUriAccepts()
        {
            foreach (string text in ValidLinks)
            {
                Uri uri;
                bool ok = WebLinks.TryGetWebUri(text, out uri);
                SelfCheckAssert.True(ok, "accepted link refused: " + text);
                SelfCheckAssert.NotNull(uri, "uri out value for " + text);
                SelfCheckAssert.True(uri.IsAbsoluteUri, "not absolute: " + text);
            }
        }

        private static void TryGetWebUriRejects()
        {
            foreach (string text in RejectedLinks)
            {
                Uri uri;
                bool ok = WebLinks.TryGetWebUri(text, out uri);
                SelfCheckAssert.True(!ok, "refused link accepted: " + (text ?? "(null)"));
                SelfCheckAssert.True(uri == null, "out value not null after refusal: " + (text ?? "(null)"));
            }
        }

        private static void TryGetWebUriTrimsEdgeSpaces()
        {
            for (int i = 0; i < TrimmedLinks.Length; i++)
            {
                string text = TrimmedLinks[i];
                Uri uri;
                bool ok = WebLinks.TryGetWebUri(text, out uri);
                SelfCheckAssert.True(ok, "edge-space link refused: [" + text + "]");
                SelfCheckAssert.NotNull(uri, "uri out value for edge-space link: [" + text + "]");
                SelfCheckAssert.Equal(TrimmedTargets[i], uri.AbsoluteUri, "trimmed target for: [" + text + "]");

                Recorder recorder = new Recorder();
                WebLinks.Launcher launcher = new WebLinks.Launcher(recorder.Start);

                SelfCheckAssert.True(launcher.OpenWebLink(text), "edge-space link not opened: [" + text + "]");
                SelfCheckAssert.Equal(1, recorder.Calls.Count, "start calls for edge-space link: [" + text + "]");
                SelfCheckAssert.Equal(TrimmedTargets[i], recorder.Calls[0].FileName, "start target for: [" + text + "]");
            }
        }

        private static void LauncherOpenWebLinkValid()
        {
            Recorder recorder = new Recorder();
            WebLinks.Launcher launcher = new WebLinks.Launcher(recorder.Start);

            bool ok = launcher.OpenWebLink("https://example.com/a?b=1");

            SelfCheckAssert.True(ok, "valid link not opened");
            SelfCheckAssert.Equal(1, recorder.Calls.Count, "start calls for one valid link");
            SelfCheckAssert.Equal("https://example.com/a?b=1", recorder.Calls[0].FileName, "start target");
            SelfCheckAssert.True(recorder.Calls[0].UseShellExecute, "UseShellExecute must be set");
        }

        private static void LauncherOpenWebLinkRejected()
        {
            foreach (string text in RejectedLinks)
            {
                Recorder recorder = new Recorder();
                WebLinks.Launcher launcher = new WebLinks.Launcher(recorder.Start);

                bool ok = launcher.OpenWebLink(text);

                SelfCheckAssert.True(!ok, "refused link reported as opened: " + (text ?? "(null)"));
                SelfCheckAssert.Equal(0, recorder.Calls.Count, "start called for refused link: " + (text ?? "(null)"));
            }
        }

        private static void LauncherOpenWebLinkStartFailure()
        {
            Recorder recorder = new Recorder { Throws = new InvalidOperationException("start failed (test)") };
            WebLinks.Launcher launcher = new WebLinks.Launcher(recorder.Start);

            bool ok = launcher.OpenWebLink("https://example.com/");

            SelfCheckAssert.True(!ok, "failed start reported as opened");
            SelfCheckAssert.Equal(1, recorder.Calls.Count, "start calls on failure");
            SelfCheckAssert.NotNull(launcher.LastError, "LastError after failure");
        }

        private static void LauncherOpenFolderDirectory()
        {
            string folder = Path.GetPathRoot(Path.GetTempPath());
            SelfCheckAssert.True(!string.IsNullOrEmpty(folder) && Directory.Exists(folder), "no existing root folder to test");

            Recorder recorder = new Recorder();
            WebLinks.Launcher launcher = new WebLinks.Launcher(recorder.Start);

            bool ok = launcher.OpenFolder(folder);

            SelfCheckAssert.True(ok, "existing folder not opened: " + folder);
            SelfCheckAssert.Equal(1, recorder.Calls.Count, "start calls for one folder");
            SelfCheckAssert.True(recorder.Calls[0].UseShellExecute, "UseShellExecute must be set for folders");
        }

        private static void LauncherOpenFolderRejected()
        {
            string file = Assembly.GetExecutingAssembly().Location;
            string missing = Path.Combine(Path.GetPathRoot(Path.GetTempPath()), "no-such-folder-arisen-b11-check");
            string[] refused =
            {
                null,
                "",
                "relative-folder",
                "\\\\server\\share",
                "//server/share",
                "C:folder-relative",
                "bad\u0007name",
                missing,
                file
            };

            foreach (string path in refused)
            {
                Recorder recorder = new Recorder();
                WebLinks.Launcher launcher = new WebLinks.Launcher(recorder.Start);

                bool ok = launcher.OpenFolder(path);

                SelfCheckAssert.True(!ok, "refused folder reported as opened: " + (path ?? "(null)"));
                SelfCheckAssert.Equal(0, recorder.Calls.Count, "start called for refused folder: " + (path ?? "(null)"));
            }
        }

        private static void LauncherNoShellString()
        {
            // The launch target is the checked text itself, as the file name, with no arguments and no shell command.
            Recorder recorder = new Recorder();
            WebLinks.Launcher launcher = new WebLinks.Launcher(recorder.Start);

            launcher.OpenWebLink("https://example.com/x");

            SelfCheckAssert.Equal(1, recorder.Calls.Count, "start calls");
            SelfCheckAssert.True(string.IsNullOrEmpty(recorder.Calls[0].Arguments), "no arguments expected");
        }
    }
}
#endif

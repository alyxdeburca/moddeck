#if SELFCHECK
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using ArisenStudio.Extensions;
using ArisenStudio.Io;
using ArisenStudio.Runtime;
using ArisenStudio.Services.Adapters;
using ArisenStudio.Services.Extra;
using ArisenStudio.Shell;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for the wave 4b UI parity batch B: webMAN LAN timeout (Q-113), Game Launcher view reuse (Q-106),
    /// Launch opens the Game Launcher (Q-026), Packages favourite button off (Q-017/Q-020), not-connected guard (Q-100),
    /// normal-mode StartupAsync gate (Q-100), default folder chain (D-26/D-187-189), settings quarantine and refused
    /// saves (D-167), bad-JSON load (D-231) and the Mono relaunch plan (D-233).
    /// Offline: the only socket is a loopback listener on 127.0.0.1 that never answers. Temp files only under a unique
    /// folder in Path.GetTempPath(), deleted in finally. Source checks find the .cs files through --source-root, the
    /// executable folder or the working directory (as StartupGateChecks does).
    /// Registration: add <c>UiParityBChecks.AddTo(cases);</c> to SelfCheckRunner.Run after StartupGateChecks.AddTo, and add
    /// <c>Tests\SelfCheck\UiParityBChecks.cs</c> to the csproj.
    /// </summary>
    internal static class UiParityBChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("UiParityB.WebMan.RequestTimeoutIs5s", RequestTimeoutIs5s));
            cases.Add(new SelfCheckCase("UiParityB.WebMan.GameTitleGivesUpAfterTimeout", GameTitleGivesUpAfterTimeout, 15));
            cases.Add(new SelfCheckCase("UiParityB.Browser.ViewRebuiltAfterDispose", ViewRebuiltAfterDispose));
            cases.Add(new SelfCheckCase("UiParityB.Shell.LaunchGameToolOpensGameLauncher", LaunchGameToolOpensGameLauncher));
            cases.Add(new SelfCheckCase("UiParityB.Shell.PackagesFavouriteButtonOff", PackagesFavouriteButtonOff));
            cases.Add(new SelfCheckCase("UiParityB.Connection.DisconnectedCommandSendsNothing", DisconnectedCommandSendsNothing));
            cases.Add(new SelfCheckCase("UiParityB.Connection.NotConnectedGuardInSource", NotConnectedGuardInSource));
            cases.Add(new SelfCheckCase("UiParityB.Gate.StartupAsyncOnlyInNormalMode", StartupAsyncOnlyInNormalMode));
            cases.Add(new SelfCheckCase("UiParityB.Folders.FallbackOrderDesktopHomeAppDataCurrent", FallbackOrderDesktopHomeAppDataCurrent));
            cases.Add(new SelfCheckCase("UiParityB.Folders.FileManagerUsesDefaultLocalFolder", FileManagerUsesDefaultLocalFolder));
            cases.Add(new SelfCheckCase("UiParityB.Settings.QuarantineNamesUtcAndNeverOverwrites", QuarantineNamesUtcAndNeverOverwrites));
            cases.Add(new SelfCheckCase("UiParityB.Settings.SaveRefusedWhenQuarantineFailed", SaveRefusedWhenQuarantineFailed));
            cases.Add(new SelfCheckCase("UiParityB.Settings.UnreadableJsonLoadKeepsDefaults", UnreadableJsonLoadKeepsDefaults));
            cases.Add(new SelfCheckCase("UiParityB.Relaunch.MonoPlanRunsMonoWithTarget", MonoPlanRunsMonoWithTarget));
        }

        private static void RequestTimeoutIs5s()
        {
            SelfCheckAssert.Equal(TimeSpan.FromSeconds(5), WebManExtensions.RequestTimeout, "webMAN LAN request timeout");
        }

        private static void GameTitleGivesUpAfterTimeout()
        {
            // A listener that never answers. The connection is accepted by the OS backlog, so the request waits for a reply
            // and must end at the 5 s timeout (the old default was 100 s).
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                Stopwatch watch = Stopwatch.StartNew();
                Task<string> task = Task.Run(() => WebManExtensions.GetGameAsync("127.0.0.1:" + port));
                SelfCheckAssert.True(task.Wait(TimeSpan.FromSeconds(30)), "GetGameAsync did not finish within 30 s");
                watch.Stop();
                SelfCheckAssert.Equal(string.Empty, task.Result, "no title from a silent console");
                SelfCheckAssert.True(watch.Elapsed < TimeSpan.FromSeconds(20), "timeout took " + watch.Elapsed.TotalSeconds + " s");
            }
            finally
            {
                listener.Stop();
            }
        }

        private static void ViewRebuiltAfterDispose()
        {
            // The form disposes the panel it was given. The next open must get a live panel, not the disposed one.
            WebManPs3GameBrowser browser = new WebManPs3GameBrowser("192.0.2.1");
            System.Windows.Forms.Control first = browser.View;
            SelfCheckAssert.NotNull(first, "first view");
            first.Dispose();
            System.Windows.Forms.Control second = browser.View;
            SelfCheckAssert.NotNull(second, "view after dispose");
            SelfCheckAssert.True(!second.IsDisposed, "view after dispose is live");
        }

        private static void LaunchGameToolOpensGameLauncher()
        {
            string text = ReadSourceText("Forms/Shell/Wiring/DialogLauncher.cs");
            SelfCheckAssert.True(text.Contains("case RibbonCommandIds.ToolsPsGamesLaunchGame: ShowPs3GameLauncher(owner, ctx); return true;"),
                "TryShowTool routes ToolsPsGamesLaunchGame to the Game Launcher");
        }

        private static void PackagesFavouriteButtonOff()
        {
            string text = ReadSourceText("Forms/Pages/Library/PkgStorePage.cs");
            SelfCheckAssert.True(text.Contains("AddFavoriteButton = false,"), "Packages Add-to-Favourites is off");
            SelfCheckAssert.True(!text.Contains("AddFavoriteButton = true"), "no enabled Packages favourite button");
        }

        private static void DisconnectedCommandSendsNothing()
        {
            WebManConsoleConnection connection = new WebManConsoleConnection(null, new Ps3FtpSession());
            Task<bool> task = Task.Run(() => connection.RunCommandAsync(RibbonCommandIds.ToolsPsPowerShutdown, null));
            SelfCheckAssert.True(task.Wait(TimeSpan.FromSeconds(10)), "RunCommandAsync finished");
            SelfCheckAssert.True(!task.Result, "no webMAN command while disconnected");
        }

        private static void NotConnectedGuardInSource()
        {
            string text = ReadSourceText("Services/Adapters/WebManConsoleConnection.cs");
            SelfCheckAssert.True(text.Contains("if (string.IsNullOrEmpty(connectedAddress))"), "not-connected guard before any send");
        }

        private static void StartupAsyncOnlyInNormalMode()
        {
            string text = ReadSourceText("Runtime/FullShellIntegration.cs");
            int index = text.IndexOf("services.StartupAsync = delegate", StringComparison.Ordinal);
            SelfCheckAssert.True(index > 0, "StartupAsync assignment found");
            int start = Math.Max(0, index - 120);
            string before = text.Substring(start, index - start);
            SelfCheckAssert.True(before.Contains("if (!smokeMode)"), "StartupAsync is assigned only when not in smoke mode");
        }

        private static void FallbackOrderDesktopHomeAppDataCurrent()
        {
            WithTempRoot(root =>
            {
                string desk = Path.Combine(root, "desk");
                string home = Path.Combine(root, "home");
                string appData = Path.Combine(root, "appdata");
                string current = Path.Combine(root, "current");
                string noDesk = Path.Combine(root, "nodesk");
                string noHome = Path.Combine(root, "nohome");
                string noAppData = Path.Combine(root, "noappdata");
                Directory.CreateDirectory(home);
                Directory.CreateDirectory(appData);
                Directory.CreateDirectory(current);
                SelfCheckAssert.Equal(home, DefaultLocalFolder.Resolve(desk, home, appData, current, Directory.Exists), "Desktop missing: Home");
                SelfCheckAssert.Equal(appData, DefaultLocalFolder.Resolve(desk, noHome, appData, current, Directory.Exists), "Home missing: ApplicationData");
                SelfCheckAssert.Equal(current, DefaultLocalFolder.Resolve(desk, noHome, noAppData, current, Directory.Exists), "only Current exists");
                Directory.CreateDirectory(desk);
                SelfCheckAssert.Equal(desk, DefaultLocalFolder.Resolve(desk, home, appData, current, Directory.Exists), "Desktop when it exists");
                SelfCheckAssert.Equal(home, DefaultLocalFolder.Resolve(noDesk, home, null, current, Directory.Exists), "null ApplicationData keeps the old order");
            });
        }

        private static void FileManagerUsesDefaultLocalFolder()
        {
            string text = ReadSourceText("Forms/Pages/FileManagerPage.cs");
            SelfCheckAssert.True(text.Contains("ArisenStudio.Io.DefaultLocalFolder.Current()"), "File Manager default is the shared chain");
            SelfCheckAssert.True(!text.Contains("SpecialFolder.Personal"), "no SpecialFolder.Personal bypass");
        }

        private static void QuarantineNamesUtcAndNeverOverwrites()
        {
            WithTempRoot(root =>
            {
                string path = Path.Combine(root, "SettingsData.json");
                File.WriteAllText(path, "{ not json");
                DateTime utc = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
                string copy;
                SelfCheckAssert.True(AppBootstrapper.TryQuarantineSettings(path, utc, out copy), "first quarantine copy");
                SelfCheckAssert.True(copy.EndsWith(".corrupt-20260102-030405", StringComparison.Ordinal), "UTC name: " + copy);
                SelfCheckAssert.Equal("{ not json", File.ReadAllText(copy), "copy keeps the bytes");
                string second;
                SelfCheckAssert.True(!AppBootstrapper.TryQuarantineSettings(path, utc, out second), "same name is not overwritten");
                SelfCheckAssert.True(second == null, "no copy reported on failure");
            });
        }

        private static void SaveRefusedWhenQuarantineFailed()
        {
            WithTempRoot(root =>
            {
                string path = Path.Combine(root, "SettingsData.json");
                File.WriteAllText(path, "unreadable");
                bool before = AppHost.SettingsSaveRefused;
                AppHost.SettingsSaveRefused = true;
                try
                {
                    SelfCheckAssert.True(!AppHost.SaveSettings(path), "save refused while the quarantine copy is missing");
                    SelfCheckAssert.Equal("unreadable", File.ReadAllText(path), "unreadable file left as it is");
                }
                finally
                {
                    AppHost.SettingsSaveRefused = before;
                }
            });
        }

        private static void UnreadableJsonLoadKeepsDefaults()
        {
            // D-231: Newtonsoft 13.0.4 rejects bad JSON; the load reports false and keeps the current settings object.
            WithTempRoot(root =>
            {
                string path = Path.Combine(root, "SettingsData.json");
                File.WriteAllText(path, "{ not json");
                var before = AppHost.Settings;
                SelfCheckAssert.True(!AppHost.LoadSettings(path), "bad JSON is reported, not loaded");
                SelfCheckAssert.True(object.ReferenceEquals(before, AppHost.Settings), "settings object not replaced");
            });
        }

        private static void MonoPlanRunsMonoWithTarget()
        {
            // D-233: the Mono relaunch plan names mono and passes the program and its arguments (pure, nothing is started).
            RelaunchPlan plan = AppRelaunch.BuildPlan(true, "/opt/app/Arisen.exe", new string[] { "Arisen.exe", "--smoke" }, "mono");
            SelfCheckAssert.NotNull(plan, "plan");
            SelfCheckAssert.Equal("mono", plan.FileName, "runner");
            SelfCheckAssert.True(plan.Arguments.StartsWith("/opt/app/Arisen.exe", StringComparison.Ordinal)
                && plan.Arguments.EndsWith("--smoke", StringComparison.Ordinal), "target then argument: " + plan.Arguments);
        }

        private static void WithTempRoot(Action<string> body)
        {
            string root = Path.Combine(Path.GetTempPath(), "arisen-uiparityb-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                body(root);
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
        }

        private static string ReadSourceText(string relative)
        {
            string path = FindSource(relative);
            if (path == null)
            {
                throw new SelfCheckFailure("source file " + relative + " not found (pass --source-root <ModDeck Mono folder>)");
            }
            return File.ReadAllText(path);
        }

        // Same search as StartupGateChecks.FindSource: --source-root, the executable folder, the working directory.
        private static string FindSource(string relative)
        {
            List<string> starts = new List<string>();
            if (SelfCheckRunner.SourceRoot != null)
            {
                starts.Add(SelfCheckRunner.SourceRoot);
            }
            starts.Add(AppDomain.CurrentDomain.BaseDirectory);
            starts.Add(Directory.GetCurrentDirectory());

            string native = relative.Replace('/', Path.DirectorySeparatorChar);
            foreach (string start in starts)
            {
                string folder = start;
                for (int depth = 0; depth < 8 && !string.IsNullOrEmpty(folder); depth++)
                {
                    string candidate = Path.Combine(folder, native);
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                    string nested = Path.Combine(Path.Combine(folder, "ModDeck Mono"), native);
                    if (File.Exists(nested))
                    {
                        return nested;
                    }
                    folder = Path.GetDirectoryName(folder);
                }
            }
            return null;
        }
    }
}
#endif

#if SELFCHECK
using System;
using System.Collections.Generic;
using System.Diagnostics;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for the MW2-060, MW2-061 and MW2-063 drafts: Services/Extra/XboxPathNormaliser.cs and
    /// Services/Extra/AppRelaunch.cs. Canned inputs only. The relaunch checks record the start call and never start a process.
    /// Registration: add <c>Mw2PartialsChecks.AddTo(cases);</c> to SelfCheckRunner.Run after
    /// <c>FakeServerPs3ControlChecks.AddTo(cases);</c>, and add <c>Tests\SelfCheck\Mw2PartialsChecks.cs</c> to the csproj.
    /// UNVERIFIED: not compiled or run on this host (no Mono).
    /// </summary>
    internal static class Mw2PartialsChecks
    {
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
            // MW2-060, MW2-061
            cases.Add(new SelfCheckCase("Settings.XboxPath.HddPrefixUpperCase", XboxHddPrefixUpperCase));
            cases.Add(new SelfCheckCase("Settings.XboxPath.LeadingBackslashTrimmed", XboxLeadingBackslashTrimmed));
            cases.Add(new SelfCheckCase("Settings.XboxPath.AuroraDriveRewritten", XboxAuroraDriveRewritten));
            cases.Add(new SelfCheckCase("Settings.XboxPath.PlainPathUnchanged", XboxPlainPathUnchanged));
            cases.Add(new SelfCheckCase("Settings.XboxPath.ShortOrNullAuroraNoThrow", XboxShortOrNullAuroraNoThrow));
            cases.Add(new SelfCheckCase("Settings.XboxPath.Idempotent", XboxIdempotent));
            cases.Add(new SelfCheckCase("Settings.XboxPath.BlankReturnedUnchanged", XboxBlankReturnedUnchanged));
            cases.Add(new SelfCheckCase("Settings.XboxPath.AuroraDriveHelper", XboxAuroraDriveHelper));

            // MW2-063
            cases.Add(new SelfCheckCase("Relaunch.Quote.Rules", RelaunchQuoteRules));
            cases.Add(new SelfCheckCase("Relaunch.Quote.TrailingBackslashDoubled", RelaunchQuoteTrailingBackslash));
            cases.Add(new SelfCheckCase("Relaunch.Plan.MonoRunsMonoWithAssembly", RelaunchPlanMono));
            cases.Add(new SelfCheckCase("Relaunch.Plan.DirectRunsElfDirectly", RelaunchPlanDirect));
            cases.Add(new SelfCheckCase("Relaunch.Plan.EmptyEntryUsesFirstWord", RelaunchPlanEmptyEntry));
            cases.Add(new SelfCheckCase("Relaunch.Plan.NoTargetGivesNull", RelaunchPlanNoTarget));
            cases.Add(new SelfCheckCase("Relaunch.Start.RefusedWhenNotAllowed", RelaunchRefusedWhenNotAllowed));
            cases.Add(new SelfCheckCase("Relaunch.Start.RecordsCallWhenAllowed", RelaunchRecordsCallWhenAllowed));
            cases.Add(new SelfCheckCase("Relaunch.Start.NullLauncherRefused", RelaunchNullLauncherRefused));
            cases.Add(new SelfCheckCase("Relaunch.Plan.MonoFullExePathUnchanged", RelaunchPlanMonoFullPath));
            cases.Add(new SelfCheckCase("Relaunch.Plan.BundledElfBareEntryRunsImage", RelaunchPlanBundledElf));
            cases.Add(new SelfCheckCase("Relaunch.Plan.MonoImageNoEntryRefused", RelaunchPlanMonoImageNoEntry));
            cases.Add(new SelfCheckCase("Relaunch.Plan.NativeUnchanged", RelaunchPlanNativeUnchanged));
            cases.Add(new SelfCheckCase("Relaunch.Plan.ImageNameClassifier", RelaunchImageNameClassifier));
            cases.Add(new SelfCheckCase("Relaunch.Start.CurrentSmokeGateRefused", RelaunchCurrentSmokeGate));
            cases.Add(new SelfCheckCase("Relaunch.Args.BundledQuotingOfOriginalArgs", RelaunchBundledArgsQuoting));
        }

        private static void XboxHddPrefixUpperCase()
        {
            SelfCheckAssert.Equal(@"Hdd:\Aurora\launch.ini",
                XboxPathNormaliser.NormaliseHddPrefix(@"HDD:\Aurora\launch.ini", @"HDD:\Aurora"), "HDD:\\ rewritten to Hdd:\\");
        }

        private static void XboxLeadingBackslashTrimmed()
        {
            SelfCheckAssert.Equal(@"Hdd:\Aurora\launch.ini",
                XboxPathNormaliser.NormaliseHddPrefix(@"\HDD:\Aurora\launch.ini", @"HDD:\Aurora"), "leading backslash removed");
        }

        private static void XboxAuroraDriveRewritten()
        {
            SelfCheckAssert.Equal(@"Hdd:\Aurora\launch.ini",
                XboxPathNormaliser.NormaliseHddPrefix(@"USB:\Aurora\launch.ini", @"USB:\Aurora"), "Aurora drive rewritten");
        }

        private static void XboxPlainPathUnchanged()
        {
            SelfCheckAssert.Equal(@"Games\launch.ini",
                XboxPathNormaliser.NormaliseHddPrefix(@"Games\launch.ini", @"HDD:\A"), "plain path unchanged");
        }

        private static void XboxShortOrNullAuroraNoThrow()
        {
            SelfCheckAssert.Equal(@"Hdd:\x", XboxPathNormaliser.NormaliseHddPrefix(@"HDD:\x", "HD"), "short Aurora path");
            SelfCheckAssert.Equal(@"Hdd:\x", XboxPathNormaliser.NormaliseHddPrefix(@"HDD:\x", null), "null Aurora path");
        }

        private static void XboxIdempotent()
        {
            string once = XboxPathNormaliser.NormaliseHddPrefix(@"HDD:\Aurora\launch.ini", @"HDD:\Aurora");
            string twice = XboxPathNormaliser.NormaliseHddPrefix(once, @"HDD:\Aurora");
            SelfCheckAssert.Equal(once, twice, "second pass changes nothing");
        }

        private static void XboxBlankReturnedUnchanged()
        {
            SelfCheckAssert.Equal("   ", XboxPathNormaliser.NormaliseHddPrefix("   ", @"HDD:\A"), "blank input returned as is");
        }

        private static void XboxAuroraDriveHelper()
        {
            SelfCheckAssert.Equal("HDD", XboxPathNormaliser.AuroraDrive(@"HDD:\Aurora"), "first three characters");
            SelfCheckAssert.True(XboxPathNormaliser.AuroraDrive("AB") == null, "two-character path gives null");
        }

        private static void RelaunchQuoteRules()
        {
            SelfCheckAssert.Equal("plain", AppRelaunch.Quote("plain"), "no quoting needed");
            SelfCheckAssert.Equal("\"A B\"", AppRelaunch.Quote("A B"), "space quoted");
            SelfCheckAssert.Equal("\"\"", AppRelaunch.Quote(""), "empty quoted");
            SelfCheckAssert.Equal("\"say \\\"hi\\\"\"", AppRelaunch.Quote("say \"hi\""), "embedded quotes escaped");
        }

        private static void RelaunchQuoteTrailingBackslash()
        {
            SelfCheckAssert.Equal(@"""C:\My Dir\\""", AppRelaunch.Quote(@"C:\My Dir\"), "trailing backslash doubled before closing quote");
        }

        private static void RelaunchPlanMono()
        {
            RelaunchPlan plan = AppRelaunch.BuildPlan(true, @"/opt/arisen/Arisen Studio Mono.exe",
                new string[] { "Arisen Studio Mono.exe", "--profile", "A B" }, "mono");
            SelfCheckAssert.NotNull(plan, "mono plan");
            SelfCheckAssert.Equal("mono", plan.FileName, "mono program");
            SelfCheckAssert.Equal("\"/opt/arisen/Arisen Studio Mono.exe\" --profile \"A B\"", plan.Arguments, "mono arguments");
        }

        private static void RelaunchPlanDirect()
        {
            RelaunchPlan plan = AppRelaunch.BuildPlan(false, "/opt/arisen/ArisenStudio",
                new string[] { "ArisenStudio" }, "mono");
            SelfCheckAssert.NotNull(plan, "direct plan");
            SelfCheckAssert.Equal("/opt/arisen/ArisenStudio", plan.FileName, "ELF runs directly");
            SelfCheckAssert.Equal("", plan.Arguments, "no arguments");
        }

        private static void RelaunchPlanEmptyEntry()
        {
            RelaunchPlan plan = AppRelaunch.BuildPlan(false, "", new string[] { "/usr/bin/arisen" }, null);
            SelfCheckAssert.NotNull(plan, "fallback plan");
            SelfCheckAssert.Equal("/usr/bin/arisen", plan.FileName, "first word used when entry is empty");
        }

        private static void RelaunchPlanNoTarget()
        {
            SelfCheckAssert.True(AppRelaunch.BuildPlan(true, null, new string[0], "mono") == null, "no target gives null");
        }

        private static void RelaunchRefusedWhenNotAllowed()
        {
            Recorder recorder = new Recorder();
            bool started = AppRelaunch.TryRelaunch(false, true, "/opt/a.exe", new string[] { "a", "--x" }, "mono",
                new AppRelaunch.StartProcess(recorder.Start));
            SelfCheckAssert.True(!started, "not allowed must not start");
            SelfCheckAssert.Equal(0, recorder.Calls.Count, "start calls when not allowed");
        }

        private static void RelaunchRecordsCallWhenAllowed()
        {
            Recorder recorder = new Recorder();
            bool started = AppRelaunch.TryRelaunch(true, true, "/opt/a.exe", new string[] { "a", "--x" }, "mono",
                new AppRelaunch.StartProcess(recorder.Start));
            SelfCheckAssert.True(started, "allowed call reported started");
            SelfCheckAssert.Equal(1, recorder.Calls.Count, "start calls when allowed");
            SelfCheckAssert.Equal("mono", recorder.Calls[0].FileName, "recorded program");
            SelfCheckAssert.Equal("/opt/a.exe --x", recorder.Calls[0].Arguments, "recorded arguments");
            SelfCheckAssert.True(!recorder.Calls[0].UseShellExecute, "UseShellExecute must be false");
        }

        private static void RelaunchNullLauncherRefused()
        {
            bool started = AppRelaunch.TryRelaunch(true, true, "/opt/a.exe", new string[] { "a" }, "mono", null);
            SelfCheckAssert.True(!started, "null launcher must not report started");
        }

        private static void RelaunchPlanMonoFullPath()
        {
            string[] args = new string[] { "Arisen Studio Mono.exe", "--profile", "A B" };
            RelaunchPlan plan = AppRelaunch.BuildCurrentPlan(true, @"/opt/arisen/Arisen Studio Mono.exe", true, "/usr/bin/mono", args, "mono");
            SelfCheckAssert.NotNull(plan, "mono plan with full exe path");
            SelfCheckAssert.Equal("mono", plan.FileName, "mono program unchanged");
            SelfCheckAssert.Equal("\"/opt/arisen/Arisen Studio Mono.exe\" --profile \"A B\"", plan.Arguments, "mono arguments unchanged");
        }

        private static void RelaunchPlanBundledElf()
        {
            string[] args = new string[] { "ArisenStudioMono.exe", "--profile", "A B" };
            RelaunchPlan plan = AppRelaunch.BuildCurrentPlan(true, "ArisenStudioMono.exe", false, "/home/u/elf/arisen-studio-mono", args, "mono");
            SelfCheckAssert.NotNull(plan, "bundled plan");
            SelfCheckAssert.Equal("/home/u/elf/arisen-studio-mono", plan.FileName, "bundled ELF runs directly, no mono prefix");
            SelfCheckAssert.Equal("--profile \"A B\"", plan.Arguments, "bundled arguments exclude argv 0");
        }

        private static void RelaunchPlanMonoImageNoEntry()
        {
            string[] args = new string[] { "ArisenStudioMono.exe", "--smoke" };
            SelfCheckAssert.True(AppRelaunch.BuildCurrentPlan(true, "ArisenStudioMono.exe", false, "/usr/bin/mono-sgen", args, "mono") == null,
                "mono image with a missing entry gives null");
            SelfCheckAssert.True(AppRelaunch.BuildCurrentPlan(true, "ArisenStudioMono.exe", false, null, args, "mono") == null,
                "no resolved image gives null");
        }

        private static void RelaunchPlanNativeUnchanged()
        {
            RelaunchPlan plan = AppRelaunch.BuildCurrentPlan(false, "/opt/arisen/ArisenStudio", false, null, new string[] { "ArisenStudio" }, "mono");
            SelfCheckAssert.NotNull(plan, "native plan");
            SelfCheckAssert.Equal("/opt/arisen/ArisenStudio", plan.FileName, "native program is the entry");
            SelfCheckAssert.Equal("", plan.Arguments, "native plan has no arguments");
        }

        private static void RelaunchImageNameClassifier()
        {
            SelfCheckAssert.True(AppRelaunch.IsMonoImage("/usr/bin/mono"), "mono is a mono image");
            SelfCheckAssert.True(AppRelaunch.IsMonoImage("/usr/bin/mono-sgen"), "mono-sgen is a mono image");
            SelfCheckAssert.True(!AppRelaunch.IsMonoImage("/home/u/elf/arisen-studio-mono"), "bundle image is not a mono image");
            SelfCheckAssert.True(!AppRelaunch.IsMonoImage("/usr/bin/monodevelop"), "similar name is not a mono image");
            SelfCheckAssert.True(!AppRelaunch.IsMonoImage(null) && !AppRelaunch.IsMonoImage(""), "blank is not a mono image");
        }

        private static void RelaunchCurrentSmokeGate()
        {
            Recorder recorder = new Recorder();
            bool started = AppRelaunch.TryRelaunchCurrent(false, new AppRelaunch.StartProcess(recorder.Start));
            SelfCheckAssert.True(!started, "not allowed must not start (smoke gate)");
            SelfCheckAssert.Equal(0, recorder.Calls.Count, "start calls when not allowed");
        }

        private static void RelaunchBundledArgsQuoting()
        {
            string[] args = new string[] { "ArisenStudioMono", "a b", "say \"hi\"", @"C:\My Dir\" };
            RelaunchPlan plan = AppRelaunch.BuildCurrentPlan(true, "ArisenStudioMono.exe", false, "/home/u/elf/arisen-studio-mono", args, "mono");
            SelfCheckAssert.NotNull(plan, "bundled plan for quoting");
            SelfCheckAssert.Equal("\"a b\" \"say \\\"hi\\\"\" \"C:\\My Dir\\\\\"", plan.Arguments, "original arguments quoted one by one");
        }
    }
}
#endif

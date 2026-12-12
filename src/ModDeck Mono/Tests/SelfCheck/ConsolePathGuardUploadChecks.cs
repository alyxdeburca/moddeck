#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Services;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for <see cref="ConsolePathGuardUpload" />. Pure string checks: no FTP, no file and no folder is touched.
    /// Each case gives its own reason on failure. Not compiled or run when written (no Mono on the drafting host).
    /// Registration: add <c>ConsolePathGuardUploadChecks.AddTo(cases);</c> to SelfCheckRunner.Run, and add
    /// <c>Tests\SelfCheck\ConsolePathGuardUploadChecks.cs</c> and <c>Services\Extra\ConsolePathGuardUpload.cs</c> to the csproj.
    /// </summary>
    internal static class ConsolePathGuardUploadChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("Services.ConsolePathGuardUpload.AcceptsRealTargets", AcceptsRealTargets));
            cases.Add(new SelfCheckCase("Services.ConsolePathGuardUpload.RefusesDotDotTemplate", RefusesDotDotTemplate));
            cases.Add(new SelfCheckCase("Services.ConsolePathGuardUpload.RefusesUnfilledPlaceholder", RefusesUnfilledPlaceholder));
            cases.Add(new SelfCheckCase("Services.ConsolePathGuardUpload.RefusesEmptyUsbFill", RefusesEmptyUsbFill));
            cases.Add(new SelfCheckCase("Services.ConsolePathGuardUpload.RefusesOtherRootAndMissingTemplate", RefusesOtherRootAndMissingTemplate));
        }

        private static string Resolve(string template, string region, string userId, string usb)
        {
            return InstallBackupPlanner.ResolveInstallPath(template, region, userId, usb);
        }

        private static void AcceptsRealTargets()
        {
            string gameTemplate = "/dev_hdd0/game/{REGION}30001/USRDIR/EBOOT.BIN";
            SelfCheckAssert.True(ConsolePathGuardUpload.IsSafeConsoleUploadTarget(gameTemplate, Resolve(gameTemplate, "BLUS", "0001", null)), "game file under USRDIR");

            string usbTemplate = "/{USBDEV}/PS3ISO/Game (USA).iso";
            SelfCheckAssert.True(ConsolePathGuardUpload.IsSafeConsoleUploadTarget(usbTemplate, Resolve(usbTemplate, "BLES", "0001", "dev_usb000")), "usb game image");

            string packagePath = "/dev_hdd0/packages/Game.pkg";
            SelfCheckAssert.True(ConsolePathGuardUpload.IsSafeConsoleUploadTarget(packagePath, packagePath), "package file, no placeholder");

            string rapPath = "/dev_hdd0/exdata/EP0001-EP0001_00-AAAA.rap";
            SelfCheckAssert.True(ConsolePathGuardUpload.IsSafeConsoleUploadTarget(rapPath, rapPath), "rap file, no placeholder");
        }

        private static void RefusesDotDotTemplate()
        {
            string template = "/dev_hdd0/game/{REGION}/../../x.bin";
            SelfCheckAssert.True(!ConsolePathGuardUpload.IsSafeConsoleUploadTarget(template, Resolve(template, "BLES", "0001", null)), "'..' that climbs out, as written");

            string inside = "/dev_hdd0/game/BLES00001/USRDIR/../../../x.bin";
            SelfCheckAssert.True(!ConsolePathGuardUpload.IsSafeConsoleUploadTarget(inside, inside), "'..' in a literal path");

            SelfCheckAssert.True(ConsolePathGuardUpload.IsSafeConsoleUploadTarget("/dev_hdd0/packages/a..b.pkg", "/dev_hdd0/packages/a..b.pkg"), "'..' inside a name is an ordinary name");
        }

        private static void RefusesUnfilledPlaceholder()
        {
            string template = "/dev_hdd0/game/{TITLEID}/USRDIR/x.bin";
            SelfCheckAssert.True(!ConsolePathGuardUpload.IsSafeConsoleUploadTarget(template, Resolve(template, "BLES", "0001", null)), "a placeholder this code never fills");

            string category = "/dev_hdd0/{CATEGORYID}/x/y.bin";
            SelfCheckAssert.True(!ConsolePathGuardUpload.IsSafeConsoleUploadTarget(category, Resolve(category, "BLES", "0001", null)), "{CATEGORYID} is not filled by ResolveInstallPath");
        }

        private static void RefusesEmptyUsbFill()
        {
            string template = "/{USBDEV}/PS3ISO/Game.iso";
            SelfCheckAssert.True(!ConsolePathGuardUpload.IsSafeConsoleUploadTarget(template, Resolve(template, "BLES", "0001", null)), "no USB device: the fill is empty, so an empty segment remains");
        }

        private static void RefusesOtherRootAndMissingTemplate()
        {
            SelfCheckAssert.True(!ConsolePathGuardUpload.IsSafeConsoleUploadTarget("/dev_flash/vsh/x.self", "/dev_flash/vsh/x.self"), "dev_flash is not an upload root");
            SelfCheckAssert.True(!ConsolePathGuardUpload.IsSafeConsoleUploadTarget(null, "/dev_hdd0/packages/Game.pkg"), "a missing template is refused, not thrown");
            SelfCheckAssert.True(!ConsolePathGuardUpload.IsSafeConsoleUploadTarget("/dev_hdd0/packages/Game.pkg", null), "a missing path is refused, not thrown");
        }
    }
}
#endif

#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for <see cref="ConsolePathGuard" />. Pure string checks: no FTP, no file and no folder is touched.
    /// Each case gives its own reason on failure. Not compiled or run when written (no Mono on the drafting host).
    /// Registration: add <c>ConsolePathGuardChecks.AddTo(cases);</c> to SelfCheckRunner.Run, and add
    /// <c>Tests\SelfCheck\ConsolePathGuardChecks.cs</c> and <c>Services\Extra\ConsolePathGuard.cs</c> to the csproj.
    /// </summary>
    internal static class ConsolePathGuardChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("Services.ConsolePathGuard.FileAccepts", FileAccepts));
            cases.Add(new SelfCheckCase("Services.ConsolePathGuard.FolderAccepts", FolderAccepts));
            cases.Add(new SelfCheckCase("Services.ConsolePathGuard.RefusesDotSegments", RefusesDotSegments));
            cases.Add(new SelfCheckCase("Services.ConsolePathGuard.RefusesEmptySegments", RefusesEmptySegments));
            cases.Add(new SelfCheckCase("Services.ConsolePathGuard.RefusesBackslashControlPlaceholder", RefusesBackslashControlPlaceholder));
            cases.Add(new SelfCheckCase("Services.ConsolePathGuard.RefusesRelativeAndEmpty", RefusesRelativeAndEmpty));
            cases.Add(new SelfCheckCase("Services.ConsolePathGuard.RefusesShallow", RefusesShallow));
            cases.Add(new SelfCheckCase("Services.ConsolePathGuard.RefusesOtherRoots", RefusesOtherRoots));
            cases.Add(new SelfCheckCase("Services.ConsolePathGuard.FolderTrailingSeparator", FolderTrailingSeparator));
            cases.Add(new SelfCheckCase("Services.ConsolePathGuard.WithoutTrailingSlash", WithoutTrailingSlash));
            cases.Add(new SelfCheckCase("Services.ConsolePathGuard.IsSafeToDeleteFolder.Callers", IsSafeToDeleteFolderCallers));
        }

        private static void FileAccepts()
        {
            SelfCheckAssert.True(ConsolePathGuard.IsSafeConsoleFilePath("/dev_hdd0/packages/Game.pkg"), "package file");
            SelfCheckAssert.True(ConsolePathGuard.IsSafeConsoleFilePath("/dev_hdd0/exdata/EP0001-EP0001_00-AAAA.rap"), "rap file");
            SelfCheckAssert.True(ConsolePathGuard.IsSafeConsoleFilePath("/dev_hdd0/game/BLUS30001/USRDIR/EBOOT.BIN"), "game file");
            SelfCheckAssert.True(ConsolePathGuard.IsSafeConsoleFilePath("/dev_usb001/PS3ISO/Game (USA).iso"), "usb file with spaces");
            SelfCheckAssert.True(ConsolePathGuard.IsSafeConsoleFilePath("/dev_usb000/PS3ISO/x.dat"), "usb file at depth three");
        }

        private static void FolderAccepts()
        {
            SelfCheckAssert.True(ConsolePathGuard.IsSafeConsoleFolder("/dev_hdd0/game/BLUS30001"), "one game folder");
            SelfCheckAssert.True(ConsolePathGuard.IsSafeConsoleFolder("/dev_hdd0/tmp/abc"), "tmp folder");
            SelfCheckAssert.True(ConsolePathGuard.IsSafeConsoleFolder("/dev_usb001/PS3ISO/Game"), "usb folder");
        }

        private static void RefusesDotSegments()
        {
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFilePath("/dev_hdd0/packages/../game/x.pkg"), "'..' in a file path");
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFilePath("/dev_hdd0/game/../../x.bin"), "'..' that climbs out");
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFolder("/dev_hdd0/game/.."), "'..' as the last segment");
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFolder("/dev_hdd0/./game/X"), "'.' segment");
            SelfCheckAssert.True(ConsolePathGuard.IsSafeConsoleFilePath("/dev_hdd0/packages/a..b.pkg"), "'..' inside a name is an ordinary name");
        }

        private static void RefusesEmptySegments()
        {
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFilePath("//dev_hdd0/packages/x.pkg"), "double leading slash");
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFilePath("/dev_hdd0//packages/x.pkg"), "empty middle segment");
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFilePath("/dev_hdd0/packages/"), "file path ending in a slash");
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFilePath("/"), "a lone slash");
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFolder("/dev_hdd0/game/BLUS30001//"), "two trailing slashes");
        }

        private static void RefusesBackslashControlPlaceholder()
        {
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFilePath("/dev_hdd0\\packages\\x.pkg"), "backslash separators");
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFilePath("/dev_hdd0/packages/a\\..\\..\\x.pkg"), "backslash climb");
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFilePath("/dev_hdd0/packages/a\u0001.pkg"), "control character");
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFilePath("/dev_hdd0/packages/a\nb.pkg"), "line feed");
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFilePath("/dev_hdd0/game/{REGION}/x.bin"), "unfilled region placeholder");
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFilePath("/{USBDEV}/x/y.dat"), "unfilled USB placeholder");
        }

        private static void RefusesRelativeAndEmpty()
        {
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFilePath(null), "null");
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFilePath(string.Empty), "empty");
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFilePath("   "), "spaces");
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFilePath("dev_hdd0/packages/x.pkg"), "no leading slash");
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFolder("game/BLUS30001"), "relative folder");
        }

        private static void RefusesShallow()
        {
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFolder("/dev_hdd0"), "the drive root");
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFolder("/dev_hdd0/game"), "the game folder itself");
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFolder("/dev_hdd0/home"), "the home folder itself");
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFolder("/dev_usb000/PS3ISO"), "a USB library folder");
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFilePath("/dev_hdd0/a.pkg"), "a file directly under the drive root");
        }

        private static void RefusesOtherRoots()
        {
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFolder("/dev_hdd1/game/BLUS30001"), "dev_hdd1 is not a listed root");
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFolder("/dev_usb004/PS3ISO/Game"), "dev_usb004 is not a listed root");
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFolder("/dev_hdd0x/game/BLUS30001"), "a root that only starts with dev_hdd0");
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFolder("/Dev_Hdd0/game/BLUS30001"), "root names are case-sensitive");
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFilePath("/etc/passwd/x"), "a local root");
        }

        private static void FolderTrailingSeparator()
        {
            // A folder is refused with its trailing slash; the caller removes one slash first (see IsSafeToDeleteFolderCallers).
            SelfCheckAssert.True(!ConsolePathGuard.IsSafeConsoleFolder("/dev_hdd0/game/BLUS30001/"), "trailing slash given to the guard");
            SelfCheckAssert.True(ConsolePathGuard.IsSafeConsoleFilePath("/dev_hdd0/game/BLUS30001/USRDIR/x.bin"), "a file path is not affected");
        }

        private static void WithoutTrailingSlash()
        {
            SelfCheckAssert.Equal("/dev_hdd0/game/BLUS30001", ConsolePathGuard.WithoutTrailingSlash("/dev_hdd0/game/BLUS30001/"), "one slash removed");
            SelfCheckAssert.Equal("/dev_hdd0/game/BLUS30001", ConsolePathGuard.WithoutTrailingSlash("/dev_hdd0/game/BLUS30001"), "no slash to remove");
            SelfCheckAssert.Equal("/", ConsolePathGuard.WithoutTrailingSlash("/"), "the single slash is kept");
            SelfCheckAssert.True(ConsolePathGuard.WithoutTrailingSlash(null) == null, "null stays null");
        }

        // The rule IsSafeToDeleteFolder in Ps3TransferConsoleOperations uses: strip one trailing slash, then check the folder.
        private static void IsSafeToDeleteFolderCallers()
        {
            SelfCheckAssert.True(!Folder("/dev_hdd0/game/"), "every game (sample template '/dev_hdd0/game/')");
            SelfCheckAssert.True(!Folder("/dev_hdd0/home/"), "every user home");
            SelfCheckAssert.True(!Folder("/dev_hdd0/tmp/"), "the whole tmp folder");
            SelfCheckAssert.True(!Folder("/dev_hdd0/game/{REGION}/"), "unfilled placeholder");
            SelfCheckAssert.True(!Folder("/dev_hdd0/game/BLUS30001/../../"), "'..' climbing out");
            SelfCheckAssert.True(Folder("/dev_hdd0/game/BLUS30001/"), "one game folder written with its usual trailing slash must still be deleted");
            SelfCheckAssert.True(Folder("/dev_hdd0/game/BLUS30001"), "one game folder without the slash");
            SelfCheckAssert.True(Folder("/dev_hdd0/tmp/abc/"), "an empty tmp folder under tmp");
            SelfCheckAssert.True(Folder("/dev_usb001/PS3ISO/Game/"), "a USB game folder");
        }

        private static bool Folder(string path)
        {
            return ConsolePathGuard.IsSafeConsoleFolder(ConsolePathGuard.WithoutTrailingSlash(path));
        }
    }
}
#endif

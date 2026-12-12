#if SELFCHECK
using System.Collections.Generic;
using ArisenStudio.Runtime;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Pure-logic checks for the PS3 directory-probe and upload hooks that FullShellIntegration wires (cross-area, granted,
    /// written by Delaunay, 2026-11-27). The expected values are the same paths ConsolePathGuardChecks already pins.
    /// Not compiled or run when written (no Mono on the drafting host).
    /// Owner of the file in the tree: Tanguy (Tests/SelfCheck/**). Copy this file to Tests/SelfCheck/TransferHookChecks.cs
    /// and register it as described in REQUESTS.md.
    /// </summary>
    internal static class TransferHookChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("PS3Hooks.ProbeAllowsGameFolder", ProbeAllowsGameFolder));
            cases.Add(new SelfCheckCase("PS3Hooks.ProbeRefusesGameFolderItself", ProbeRefusesGameFolderItself));
            cases.Add(new SelfCheckCase("PS3Hooks.ProbeRefusesTraversal", ProbeRefusesTraversal));
            cases.Add(new SelfCheckCase("PS3Hooks.ProbeRefusesEmpty", ProbeRefusesEmpty));
            cases.Add(new SelfCheckCase("PS3Hooks.UploadAllowsPackagePath", UploadAllowsPackagePath));
            cases.Add(new SelfCheckCase("PS3Hooks.UploadRefusesTraversal", UploadRefusesTraversal));
            cases.Add(new SelfCheckCase("PS3Hooks.UploadRefusesDoubleSlash", UploadRefusesDoubleSlash));
            cases.Add(new SelfCheckCase("PS3Hooks.UploadRefusesEmpty", UploadRefusesEmpty));
        }

        private static void ProbeAllowsGameFolder()
        {
            SelfCheckAssert.True(FullShellIntegration.ConsoleDirectoryProbeAllowed("/dev_hdd0/game/BLUS30001"), "a game folder under /dev_hdd0/game is probed");
        }

        private static void ProbeRefusesGameFolderItself()
        {
            SelfCheckAssert.True(!FullShellIntegration.ConsoleDirectoryProbeAllowed("/dev_hdd0/game"), "the game folder itself is not probed (ConsolePathGuardChecks :87)");
        }

        private static void ProbeRefusesTraversal()
        {
            SelfCheckAssert.True(!FullShellIntegration.ConsoleDirectoryProbeAllowed("/dev_hdd0/game/.."), "'..' as the last segment is refused (ConsolePathGuardChecks :51)");
        }

        private static void ProbeRefusesEmpty()
        {
            SelfCheckAssert.True(!FullShellIntegration.ConsoleDirectoryProbeAllowed(""), "an empty path is refused");
            SelfCheckAssert.True(!FullShellIntegration.ConsoleDirectoryProbeAllowed(null), "a null path is refused");
        }

        private static void UploadAllowsPackagePath()
        {
            SelfCheckAssert.True(FullShellIntegration.ConsoleUploadRemotePathAllowed("/dev_hdd0/packages/Game.pkg"), "a package file path is allowed (ConsolePathGuardChecks :33)");
        }

        private static void UploadRefusesTraversal()
        {
            SelfCheckAssert.True(!FullShellIntegration.ConsoleUploadRemotePathAllowed("/dev_hdd0/packages/../game/x.pkg"), "'..' in a file path is refused (ConsolePathGuardChecks :49)");
        }

        private static void UploadRefusesDoubleSlash()
        {
            SelfCheckAssert.True(!FullShellIntegration.ConsoleUploadRemotePathAllowed("//dev_hdd0/packages/x.pkg"), "a double leading slash is refused (ConsolePathGuardChecks :58)");
        }

        private static void UploadRefusesEmpty()
        {
            SelfCheckAssert.True(!FullShellIntegration.ConsoleUploadRemotePathAllowed(""), "an empty remote path is refused");
            SelfCheckAssert.True(!FullShellIntegration.ConsoleUploadRemotePathAllowed(null), "a null remote path is refused");
        }
    }
}
#endif

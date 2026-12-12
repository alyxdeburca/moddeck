#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Shell.Wiring;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// The Custom Mods nav visibility rule (CustomModsNavRule). Pure and offline: each case calls the rule with fixed
    /// inputs. The rule has no platform input, so no case varies the platform. Nothing here opens a window or a socket.
    /// Registration: add <c>CustomModsNavChecks.AddTo(cases);</c> to SelfCheckRunner.Run after IntegrationChecks.AddTo, and
    /// add <c>Tests\SelfCheck\CustomModsNavChecks.cs</c> to the csproj.
    /// </summary>
    internal static class CustomModsNavChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("Shell.CustomModsNav.HiddenInReleaseByDefault", HiddenInReleaseByDefault));
            cases.Add(new SelfCheckCase("Shell.CustomModsNav.VisibleInDebug", VisibleInDebug));
            cases.Add(new SelfCheckCase("Shell.CustomModsNav.OwnerOptionShowsInRelease", OwnerOptionShowsInRelease));
            cases.Add(new SelfCheckCase("Shell.CustomModsNav.OwnerOptionDefaultIsHidden", OwnerOptionDefaultIsHidden));
            cases.Add(new SelfCheckCase("Shell.CustomModsNav.DebugAndOwnerBothVisible", DebugAndOwnerBothVisible));
        }

        private static void HiddenInReleaseByDefault()
        {
            // Old MainWindow.cs:10268 under #if !DEBUG: Release with the owner option off hides the leaf.
            SelfCheckAssert.Equal(false, CustomModsNavRule.IsVisible(false, false), "Release, owner option off");
        }

        private static void VisibleInDebug()
        {
            // Old MainWindow.cs:10268 is compiled out in a Debug build, so the leaf keeps its visible designer default.
            SelfCheckAssert.Equal(true, CustomModsNavRule.IsVisible(true, false), "Debug, owner option off");
        }

        private static void OwnerOptionShowsInRelease()
        {
            SelfCheckAssert.Equal(true, CustomModsNavRule.IsVisible(false, true), "Release, owner option on");
        }

        private static void OwnerOptionDefaultIsHidden()
        {
            // The shipped default must match the old Release behaviour. Change it only with the owner's decision.
            SelfCheckAssert.Equal(false, CustomModsNavRule.OwnerShowInRelease, "owner option default");
        }

        private static void DebugAndOwnerBothVisible()
        {
            SelfCheckAssert.Equal(true, CustomModsNavRule.IsVisible(true, true), "Debug, owner option on");
        }
    }
}
#endif

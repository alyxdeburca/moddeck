#if SELFCHECK
using System.Collections.Generic;
using ArisenStudio.Services.Extra;
using ArisenStudio.Shell;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// In-memory checks for StatusTextsRibbon. The expected kinds match the webMAN kinds in StatusTexts, which copy the old
    /// MainWindow texts. No dialog, no file, no network. Not compiled or run when written.
    /// Registration: add <c>StatusTextRibbonChecks.AddTo(cases);</c> after <c>StatusTextChecks.AddTo(cases);</c> in the
    /// SELFCHECK block of SelfCheckRunner.Run, and add <c>Tests\SelfCheck\StatusTextRibbonChecks.cs</c> to the csproj.
    /// </summary>
    internal static class StatusTextRibbonChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("StatusTextRibbon.KindFor.PowerLaunchUnmount", KindForPowerLaunchUnmount));
            cases.Add(new SelfCheckCase("StatusTextRibbon.KindFor.OtherIdsNull", KindForOtherIdsNull));
            cases.Add(new SelfCheckCase("StatusTextRibbon.KindFor.TextsResolve", KindForTextsResolve));
        }

        private static void KindForPowerLaunchUnmount()
        {
            SelfCheckAssert.Equal("Shutdown", StatusTextsRibbon.WebManKindFor(RibbonCommandIds.ToolsPsPowerShutdown), "Shutdown");
            SelfCheckAssert.Equal("Restart", StatusTextsRibbon.WebManKindFor(RibbonCommandIds.ToolsPsPowerRestart), "Restart");
            SelfCheckAssert.Equal("SoftReboot", StatusTextsRibbon.WebManKindFor(RibbonCommandIds.ToolsPsPowerSoftReboot), "SoftReboot");
            SelfCheckAssert.Equal("HardReboot", StatusTextsRibbon.WebManKindFor(RibbonCommandIds.ToolsPsPowerHardReboot), "HardReboot");
            SelfCheckAssert.Equal("QuickReboot", StatusTextsRibbon.WebManKindFor(RibbonCommandIds.ToolsPsPowerQuickReboot), "QuickReboot");
            SelfCheckAssert.Equal("Launch", StatusTextsRibbon.WebManKindFor(RibbonCommandIds.ToolsPsGamesLaunchGame), "Launch");
            SelfCheckAssert.Equal("Unmount", StatusTextsRibbon.WebManKindFor(RibbonCommandIds.ToolsPsGamesUnmount), "Unmount");
        }

        private static void KindForOtherIdsNull()
        {
            SelfCheckAssert.True(StatusTextsRibbon.WebManKindFor(RibbonCommandIds.ToolsPsGamesOpenGui) == null, "OpenGui is not a power/launch/unmount id");
            SelfCheckAssert.True(StatusTextsRibbon.WebManKindFor(RibbonCommandIds.ToolsPsNotifyMessage) == null, "Notify is not mapped");
            SelfCheckAssert.True(StatusTextsRibbon.WebManKindFor(RibbonCommandIds.ToolsXboxPowerShutdown) == null, "Xbox power is not mapped");
            SelfCheckAssert.True(StatusTextsRibbon.WebManKindFor(null) == null, "null id is not mapped");
        }

        private static void KindForTextsResolve()
        {
            string kind = StatusTextsRibbon.WebManKindFor(RibbonCommandIds.ToolsPsGamesUnmount);
            SelfCheckAssert.Equal("webMAN Commands - Unmounting Game...", StatusTexts.WebManBusy(kind), "Unmount busy via helper");
            SelfCheckAssert.Equal("webMAN Commands - Successfully Unmounted Game", StatusTexts.WebManDone(kind), "Unmount done via helper");
        }
    }
}
#endif

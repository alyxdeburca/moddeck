#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Shell;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Pure checks of the enable and visible states of the Tools-tab buttons (old MainWindow.Designer.cs:10302-10345 and
    /// RibbonGroupModdingTools / webMAN / XBDM item lists). See RibbonConsoleStateTable and RibbonBar.ApplyConsoleState.
    /// </summary>
    internal static class RibbonToolVisibilityChecks
    {
        /// <summary>Registers the pure checks of the Tools-tab states.</summary>
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("RibbonTools.ToolVisible.NeedsBothSections", ToolVisibleNeedsBoth));
            cases.Add(new SelfCheckCase("RibbonTools.Ps3Disconnected.ButtonsShownDisabled", Ps3Disconnected));
            cases.Add(new SelfCheckCase("RibbonTools.Ps3ConnectedNoWebMan.BootPluginsDisabled", Ps3ConnectedNoWebMan));
            cases.Add(new SelfCheckCase("RibbonTools.Ps3ConnectedWebMan.BootPluginsEnabled", Ps3ConnectedWebMan));
            cases.Add(new SelfCheckCase("RibbonTools.XboxConnected.ToolsEnabled", XboxConnected));
            cases.Add(new SelfCheckCase("RibbonTools.NoConsole.ModdingGroupShownDisabled", NoConsoleHidden));
            cases.Add(new SelfCheckCase("RibbonTools.XboxOffline.ResignerStillEnabled", XboxOfflineResigner));
        }

        // A tool button is visible only when the Modding group is shown and the platform rule for the button allows it.
        private static void ToolVisibleNeedsBoth()
        {
            SelfCheckAssert.True(RibbonConsoleStateTable.ToolVisible(true, true), "section and item visible: shown");
            SelfCheckAssert.True(!RibbonConsoleStateTable.ToolVisible(false, true), "hidden section hides the item");
            SelfCheckAssert.True(!RibbonConsoleStateTable.ToolVisible(true, false), "hidden item stays hidden");
        }

        private static void Ps3Disconnected()
        {
            RibbonConsoleState s = RibbonConsoleStateTable.For(Platform.PS3, false, false);
            SelfCheckAssert.True(RibbonConsoleStateTable.ToolVisible(s.ModdingMenuVisible, s.PsToolsVisible), "PS3 tools are shown while disconnected");
            SelfCheckAssert.True(!s.PsToolsEnabled, "PS3 tools are disabled while disconnected");
            SelfCheckAssert.True(!s.BootPluginsEnabled, "Boot Plugins Editor is disabled while disconnected");
        }

        private static void Ps3ConnectedNoWebMan()
        {
            RibbonConsoleState s = RibbonConsoleStateTable.For(Platform.PS3, true, false);
            SelfCheckAssert.True(s.PsToolsEnabled, "PS3 tools are enabled when connected");
            SelfCheckAssert.True(!s.BootPluginsEnabled, "Boot Plugins Editor needs webMAN");
        }

        private static void Ps3ConnectedWebMan()
        {
            RibbonConsoleState s = RibbonConsoleStateTable.For(Platform.PS3, true, true);
            SelfCheckAssert.True(s.BootPluginsEnabled, "Boot Plugins Editor is enabled when connected with webMAN");
        }

        private static void XboxConnected()
        {
            RibbonConsoleState s = RibbonConsoleStateTable.For(Platform.XBOX360, true, false);
            SelfCheckAssert.True(s.XboxToolsEnabled, "Xbox tools are enabled when connected");
            SelfCheckAssert.True(s.XbdmEnabled, "XBDM commands are enabled when connected");
        }

        private static void NoConsoleHidden()
        {
            // Visual order (CI run 12): with no profile the Tools groups are shown, all disabled.
            RibbonConsoleState s = RibbonConsoleStateTable.For(null, false, false);
            SelfCheckAssert.True(s.ModdingMenuVisible, "the Modding group is shown with no console profile");
            SelfCheckAssert.True(s.WebManVisible, "the webMAN group is shown with no profile (disabled)");
            SelfCheckAssert.True(s.XbdmVisible, "the XBDM group is shown with no profile (disabled)");
            SelfCheckAssert.True(!s.WebManEnabled && !s.XboxToolsEnabled && !s.XbdmEnabled && !s.PsToolsEnabled, "every console tool is disabled with no profile");
        }

        // The Game Save Resigner works offline (old rule kept in RibbonBar.ApplyConsoleState).
        private static void XboxOfflineResigner()
        {
            RibbonConsoleState s = RibbonConsoleStateTable.For(Platform.XBOX360, false, false);
            SelfCheckAssert.True(s.GameSaveResignerEnabled, "the Game Save Resigner is enabled without a connection");
        }
    }
}
#endif

#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Shell;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Offline table checks for the ribbon console state (<see cref="RibbonConsoleStateTable" />). No window is created.
    /// Each expected string lists the twelve flags in this order: scanXboxVisible, psToolsVisible, psToolsEnabled,
    /// bootPluginsEnabled, webManVisible, webManEnabled, xboxToolsVisible, xboxToolsEnabled, gameSaveResignerEnabled,
    /// xbdmVisible, xbdmEnabled, moddingMenuVisible. 1 is true, 0 is false.
    /// Registration: add <c>RibbonConsoleStateChecks.AddTo(cases);</c> to SelfCheckRunner.Run after IntegrationChecks.AddTo,
    /// and add <c>Tests\SelfCheck\RibbonConsoleStateChecks.cs</c> to the csproj. Not compiled or run when written.
    /// </summary>
    internal static class RibbonConsoleStateChecks
    {
        private const string AllHidden = "0 0 0 0 0 0 0 0 0 0 0 0";

        // No profile (E-4): the PS3, webMAN, Xbox and XBDM groups and the Modding group are shown, and every console command
        // is disabled. Derived from RibbonConsoleStateTable.For(null, ...): psToolsVisible, webManVisible, xboxToolsVisible,
        // xbdmVisible and moddingMenuVisible are 1; every Enabled flag and scanXboxVisible and gameSaveResignerEnabled are 0.
        private const string NullProfileShown = "0 1 0 0 1 0 1 0 0 1 0 1";

        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("Ribbon.ConsoleState.NullProfile.Disconnected", NullProfileDisconnected));
            cases.Add(new SelfCheckCase("Ribbon.ConsoleState.NullProfile.Connected", NullProfileConnected));
            cases.Add(new SelfCheckCase("Ribbon.ConsoleState.PS3.Disconnected", Ps3Disconnected));
            cases.Add(new SelfCheckCase("Ribbon.ConsoleState.PS3.Connected", Ps3Connected));
            cases.Add(new SelfCheckCase("Ribbon.ConsoleState.PS3.ConnectedNoWebMan", Ps3ConnectedNoWebMan));
            cases.Add(new SelfCheckCase("Ribbon.ConsoleState.PS4.Disconnected", Ps4Disconnected));
            cases.Add(new SelfCheckCase("Ribbon.ConsoleState.PS4.Connected", Ps4Connected));
            cases.Add(new SelfCheckCase("Ribbon.ConsoleState.Xbox360.Disconnected", Xbox360Disconnected));
            cases.Add(new SelfCheckCase("Ribbon.ConsoleState.Xbox360.Connected", Xbox360Connected));
        }

        // No profile (E-4): the groups are shown disabled, not hidden.
        private static void NullProfileDisconnected()
        {
            Expect("NullProfile.Disconnected", RibbonConsoleStateTable.For(null, false, false), NullProfileShown);
        }

        private static void NullProfileConnected()
        {
            Expect("NullProfile.Connected", RibbonConsoleStateTable.For(null, true, true), NullProfileShown);
        }

        // Old :10269-10366 with Platform == PS3 and IsConsoleConnected false or true.
        private static void Ps3Disconnected()
        {
            Expect("PS3.Disconnected", RibbonConsoleStateTable.For(Platform.PS3, false, false), "0 1 0 0 1 0 0 0 0 0 0 1");
        }

        private static void Ps3Connected()
        {
            Expect("PS3.Connected", RibbonConsoleStateTable.For(Platform.PS3, true, true), "0 1 1 1 1 1 0 0 0 0 0 1");
        }

        private static void Ps3ConnectedNoWebMan()
        {
            // Old :10318 Boot Plugins Editor needs IsWebManInstalled; the other PS3 tools do not.
            Expect("PS3.ConnectedNoWebMan", RibbonConsoleStateTable.For(Platform.PS3, true, false), "0 1 1 0 1 1 0 0 0 0 0 1");
        }

        // PS4 has no tool commands (old :1323-1326 is empty), so every flag is hidden or disabled.
        private static void Ps4Disconnected()
        {
            Expect("PS4.Disconnected", RibbonConsoleStateTable.For(Platform.PS4, false, false), AllHidden);
        }

        private static void Ps4Connected()
        {
            Expect("PS4.Connected", RibbonConsoleStateTable.For(Platform.PS4, true, true), AllHidden);
        }

        // Old :10277-10366 with Platform == XBOX360. Game Save Resigner (:10333) is enabled without a connection.
        private static void Xbox360Disconnected()
        {
            Expect("Xbox360.Disconnected", RibbonConsoleStateTable.For(Platform.XBOX360, false, false), "1 0 0 0 0 0 1 0 1 1 0 1");
        }

        private static void Xbox360Connected()
        {
            Expect("Xbox360.Connected", RibbonConsoleStateTable.For(Platform.XBOX360, true, true), "1 0 0 0 0 0 1 1 1 1 1 1");
        }

        private static void Expect(string name, RibbonConsoleState state, string expected)
        {
            string actual = Describe(state);
            if (!string.Equals(actual, expected, StringComparison.Ordinal))
            {
                throw new SelfCheckFailure(name + ": expected [" + expected + "] but got [" + actual + "]");
            }
        }

        private static string Describe(RibbonConsoleState s)
        {
            return Flag(s.ScanXboxVisible) + " "
                + Flag(s.PsToolsVisible) + " "
                + Flag(s.PsToolsEnabled) + " "
                + Flag(s.BootPluginsEnabled) + " "
                + Flag(s.WebManVisible) + " "
                + Flag(s.WebManEnabled) + " "
                + Flag(s.XboxToolsVisible) + " "
                + Flag(s.XboxToolsEnabled) + " "
                + Flag(s.GameSaveResignerEnabled) + " "
                + Flag(s.XbdmVisible) + " "
                + Flag(s.XbdmEnabled) + " "
                + Flag(s.ModdingMenuVisible);
        }

        private static string Flag(bool value)
        {
            return value ? "1" : "0";
        }
    }
}
#endif

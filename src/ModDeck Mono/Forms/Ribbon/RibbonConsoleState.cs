using System;

namespace ArisenStudio.Shell
{
    /// <summary>
    /// The visibility and enabled state of each console tool command on the ribbon, for one platform and connection state.
    /// Pure data with no controls, so the table can be checked without a window. Built by
    /// <see cref="RibbonConsoleStateTable.For" /> and applied by <c>RibbonBar.ApplyConsoleState</c>.
    /// Each flag cites the old EnableConsoleActions expression it reproduces (MainWindow.cs 10265-10372, release builds only).
    /// </summary>
    internal sealed class RibbonConsoleState
    {
        public RibbonConsoleState(
            bool scanXboxVisible,
            bool psToolsVisible,
            bool psToolsEnabled,
            bool bootPluginsEnabled,
            bool webManVisible,
            bool webManEnabled,
            bool xboxToolsVisible,
            bool xboxToolsEnabled,
            bool gameSaveResignerEnabled,
            bool xbdmVisible,
            bool xbdmEnabled,
            bool moddingMenuVisible)
        {
            ScanXboxVisible = scanXboxVisible;
            PsToolsVisible = psToolsVisible;
            PsToolsEnabled = psToolsEnabled;
            BootPluginsEnabled = bootPluginsEnabled;
            WebManVisible = webManVisible;
            WebManEnabled = webManEnabled;
            XboxToolsVisible = xboxToolsVisible;
            XboxToolsEnabled = xboxToolsEnabled;
            GameSaveResignerEnabled = gameSaveResignerEnabled;
            XbdmVisible = xbdmVisible;
            XbdmEnabled = xbdmEnabled;
            ModdingMenuVisible = moddingMenuVisible;
        }

        /// <summary>Xbox Scan Xbox Consoles command (old ButtonScanXboxConsoles, :10277). Its Enabled is not set by the old code.</summary>
        public bool ScanXboxVisible { get; }

        /// <summary>PS3 tool commands: Game Updates, Backup Files Managers, Package Manager, Console Manager, Game Regions, Boot Plugins Editor (:10284-10318).</summary>
        public bool PsToolsVisible { get; }

        /// <summary>Enabled for the PS3 tool commands other than Boot Plugins Editor: connected and PS3 (:10288-10312).</summary>
        public bool PsToolsEnabled { get; }

        /// <summary>Boot Plugins Editor: connected, webMAN installed and PS3 (:10318).</summary>
        public bool BootPluginsEnabled { get; }

        /// <summary>webMAN Commands group (RibbonGroupWebManCommands, :10320).</summary>
        public bool WebManVisible { get; }

        /// <summary>webMAN Commands group: connected and PS3 (:10321).</summary>
        public bool WebManEnabled { get; }

        /// <summary>Xbox tool commands other than Game Save Resigner (:10335-10363).</summary>
        public bool XboxToolsVisible { get; }

        /// <summary>Xbox tool commands other than Game Save Resigner: connected and Xbox 360 (:10339-10363).</summary>
        public bool XboxToolsEnabled { get; }

        /// <summary>Game Save Resigner: Xbox 360 only, not connection-dependent (:10333).</summary>
        public bool GameSaveResignerEnabled { get; }

        /// <summary>XBDM Commands group (RibbonGroupXbdmCommands, :10365).</summary>
        public bool XbdmVisible { get; }

        /// <summary>XBDM Commands group: connected and Xbox 360 (:10366).</summary>
        public bool XbdmEnabled { get; }

        /// <summary>
        /// Modding Tools drop-down. The old code has no flag for it; its PS3 and Xbox items sat in a group that stayed visible
        /// (old :10277-10366). The port hides the drop-down when neither PS3 nor Xbox applies (RibbonBar.cs 200-207), so PS4
        /// and no profile hide it, where the old empty group stayed visible for PS4.
        /// </summary>
        public bool ModdingMenuVisible { get; }
    }

    /// <summary>
    /// Maps the console platform and connection state to the ribbon tool state. The platform is null when there is no
    /// console profile: then every console tool is hidden and disabled. The old app can reach zero profiles in a session
    /// (ConnectionsDialog.cs:346-358 deletes the last one). Its static Platform defaults to PS3 (MainWindow.cs:108, Enums.cs:38-41),
    /// so the old ribbon in that state is not verified; EnableConsoleActions runs only in release builds (MainWindow.cs:10267).
    /// The port previously used PS3 as the fallback (ShellController.cs:546).
    /// PS4 has no tool commands (old :1323-1326 is empty); XBOX360 and PS3 match the old expressions for every profile.
    /// Unverified: needs a Mono build; the self-check cases are in Tests/SelfCheck/RibbonConsoleStateChecks.cs.
    /// </summary>
    internal static class RibbonConsoleStateTable
    {
        /// <summary>
        /// A Tools-tab button is shown when its section is shown and its own rule allows it (old drop-down items sat inside a
        /// menu that was hidden as a whole; the buttons now carry both rules). Pure.
        /// </summary>
        public static bool ToolVisible(bool sectionVisible, bool itemVisible)
        {
            return sectionVisible && itemVisible;
        }

        /// <summary>
        /// The state for a platform (null = no console profile) and the connection. webManInstalled is only read when connected.
        /// </summary>
        /// <param name="platform">The platform of the connected profile, else the default profile; null when there is none.</param>
        /// <param name="connected">True while a console is connected.</param>
        /// <param name="webManInstalled">True when webMAN was detected on the connected PS3.</param>
        public static RibbonConsoleState For(Platform? platform, bool connected, bool webManInstalled)
        {
            bool ps3 = platform == Platform.PS3;
            bool xbox = platform == Platform.XBOX360;

            // No profile (platform null): the Tools groups stay visible but disabled, as the old app showed them (visual order,
            // CI run 12). The Xbox scan command is still only for an Xbox profile.
            bool noProfile = platform == null;

            return new RibbonConsoleState(
                scanXboxVisible: xbox,
                psToolsVisible: ps3 || noProfile,
                psToolsEnabled: connected && ps3,
                bootPluginsEnabled: connected && webManInstalled && ps3,
                webManVisible: ps3 || noProfile,
                webManEnabled: connected && ps3,
                xboxToolsVisible: xbox || noProfile,
                xboxToolsEnabled: connected && xbox,
                gameSaveResignerEnabled: xbox,
                xbdmVisible: xbox || noProfile,
                xbdmEnabled: connected && xbox,
                moddingMenuVisible: ps3 || xbox || noProfile);
        }
    }
}

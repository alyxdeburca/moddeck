using ArisenStudio.Shell;

namespace ArisenStudio.Services.Extra
{
    /// <summary>
    /// Maps a PS3 ribbon command id to the webMAN kind that <see cref="StatusTexts" /> uses. Only the five power commands,
    /// the launch command and the unmount command map. Every other id returns null, so its status text is not changed.
    /// Pure: no UI, no file or network access. Drafted on a host with no Mono: not compiled or run.
    /// </summary>
    public static class StatusTextsRibbon
    {
        /// <summary>
        /// Returns the webMAN kind ("Shutdown", "Restart", "SoftReboot", "HardReboot", "QuickReboot", "Launch" or "Unmount")
        /// for a ribbon command id, or null when the command has no webMAN status text in this helper.
        /// </summary>
        public static string WebManKindFor(string commandId)
        {
            switch (commandId)
            {
                case RibbonCommandIds.ToolsPsPowerShutdown:
                    return "Shutdown";
                case RibbonCommandIds.ToolsPsPowerRestart:
                    return "Restart";
                case RibbonCommandIds.ToolsPsPowerSoftReboot:
                    return "SoftReboot";
                case RibbonCommandIds.ToolsPsPowerHardReboot:
                    return "HardReboot";
                case RibbonCommandIds.ToolsPsPowerQuickReboot:
                    return "QuickReboot";
                case RibbonCommandIds.ToolsPsGamesLaunchGame:
                    return "Launch";
                case RibbonCommandIds.ToolsPsGamesUnmount:
                    return "Unmount";
                default:
                    return null;
            }
        }
    }
}

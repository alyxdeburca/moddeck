namespace ArisenStudio.Services.Extra
{
    /// <summary>
    /// Status-bar texts that the old MainWindow set, built as plain strings. Each text is copied from the old source
    /// (the MainWindow.cs line is in the comment), so a self-check can compare it with the old literal. No UI, no resource
    /// lookup, no file or network access. Drafted on a host with no Mono: not compiled or run.
    /// </summary>
    public static class StatusTexts
    {
        /// <summary>
        /// Old MainWindow.cs:1096 formats CONNECTING_TO_CONSOLE ("Connecting to: {0}", en_US) with "Name (Address)".
        /// </summary>
        public static string ConnectingTo(string consoleName, string address)
        {
            return "Connecting to: " + (consoleName ?? string.Empty) + " (" + (address ?? string.Empty) + ")";
        }

        /// <summary>
        /// Old MainWindow.cs:1248 appends "." to SUCCESS_CONNECTED, whose en_US value already ends in a period. The old bar
        /// therefore shows two periods. Kept for parity; the owner may decide to drop one.
        /// </summary>
        public static string ConnectSucceeded()
        {
            return "Successfully connected to console..";
        }

        /// <summary>
        /// Localised form of <see cref="ConnectingTo(string, string)" />: <paramref name="template" /> is the CONNECTING_TO_CONSOLE
        /// text ("Connecting to: {0}"), and the argument is "name (address)", as the old MainWindow.cs:1096 passed it.
        /// A null template gives the English text.
        /// </summary>
        public static string ConnectingTo(string template, string consoleName, string address)
        {
            string argument = (consoleName ?? string.Empty) + " (" + (address ?? string.Empty) + ")";
            return string.Format(template ?? "Connecting to: {0}", argument);
        }

        /// <summary>
        /// Localised <see cref="ConnectSucceeded()" />: the SUCCESS_CONNECTED text plus "." (old MainWindow.cs:1248). A null text
        /// gives the English text.
        /// </summary>
        public static string ConnectSucceeded(string successConnectedText)
        {
            return (successConnectedText ?? "Successfully connected to console.") + ".";
        }

        /// <summary>Localised <see cref="Disconnecting()" /> (DISCONNECTING_FROM_CONSOLE, old MainWindow.cs:1289).</summary>
        public static string Disconnecting(string text)
        {
            return text ?? "Disconnecting from console.";
        }

        /// <summary>Localised <see cref="Disconnected()" /> (SUCCESS_DISCONNECTED, old MainWindow.cs:1336).</summary>
        public static string Disconnected(string text)
        {
            return text ?? "Successfully disconnected from console.";
        }

        /// <summary>
        /// Localised settings-load failure: "Unable to load application settings data. " + ERROR + ": " + message (MainWindow.cs:10572).
        /// <paramref name="errorWord" /> is the ERROR text; null gives "Error".
        /// </summary>
        public static string SettingsLoadFailed(string errorWord, string message)
        {
            return "Unable to load application settings data. " + (errorWord ?? "Error") + ": " + (message ?? string.Empty);
        }

        /// <summary>Old MainWindow.cs:1267 (UNABLE_TO_CONNECT). The exception goes to the error dialog, not the bar.</summary>
        public static string UnableToConnect()
        {
            return "Unable to connect to console.";
        }

        /// <summary>Old MainWindow.cs:1289 (DISCONNECTING_FROM_CONSOLE).</summary>
        public static string Disconnecting()
        {
            return "Disconnecting from console.";
        }

        /// <summary>Old MainWindow.cs:1336 (SUCCESS_DISCONNECTED).</summary>
        public static string Disconnected()
        {
            return "Successfully disconnected from console.";
        }

        /// <summary>Old MainWindow.cs:759. The bar text has no error detail; the error only goes to a message box.</summary>
        public static string LogFileOpenFailed()
        {
            return "Failed to open Log file...";
        }

        /// <summary>
        /// Old MainWindow.cs:10572: "Unable to load application settings data. " + ERROR ("Error") + ": " + message.
        /// </summary>
        public static string SettingsLoadFailed(string message)
        {
            return "Unable to load application settings data. Error: " + (message ?? string.Empty);
        }

        /// <summary>Busy text for a webMAN command kind, or null when the kind is not one of the known kinds.</summary>
        public static string WebManBusy(string kind)
        {
            return WebManText(kind, true);
        }

        /// <summary>Done text for a webMAN command kind, or null when the kind is not one of the known kinds.</summary>
        public static string WebManDone(string kind)
        {
            return WebManText(kind, false);
        }

        /// <summary>Old MainWindow.cs:1011: an empty notify message cancels.</summary>
        public const string NoMessageCancelled = "No message was entered. Cancelled.";

        /// <summary>Old MainWindow.cs:1015.</summary>
        public static string NotifyBusy()
        {
            return "webMAN Commands - Notifying Message...";
        }

        /// <summary>Old MainWindow.cs:1017.</summary>
        public static string NotifyDone(string message)
        {
            return "webMAN Commands - Message Notified: " + (message ?? string.Empty);
        }

        private static string WebManText(string kind, bool busy)
        {
            switch (kind)
            {
                // Old MainWindow.cs:857 and :859.
                case "Shutdown":
                    return busy ? "webMAN Commands - Shutting Down Console..." : "webMAN Commands - Successfully Shutdown Console.";
                // Old MainWindow.cs:865 and :867.
                case "Restart":
                    return busy ? "webMAN Commands - Restarting Console..." : "webMAN Commands - Successfully Restarted Console.";
                // Old MainWindow.cs:873 and :875.
                case "SoftReboot":
                    return busy ? "webMAN Commands - Soft Rebooting Console..." : "webMAN Commands - Successfully Soft Rebooted Console.";
                // Old MainWindow.cs:881 and :883.
                case "HardReboot":
                    return busy ? "webMAN Commands - Hard Rebooting Console..." : "webMAN Commands - Successfully Hard Rebooted Console.";
                // Old MainWindow.cs:889 and :891.
                case "QuickReboot":
                    return busy ? "webMAN Commands - Quick Rebooting Console..." : "webMAN Commands - Successfully Quick Rebooted Console.";
                // Old MainWindow.cs:897 and :901.
                case "OpenGameLauncher":
                    return busy ? "webMAN Commands - Opening Game Launcher..." : "webMAN Commands - Successfully Opened Game Launcher.";
                // Old MainWindow.cs:993 and :995. The old done text has no final period.
                case "Unmount":
                    return busy ? "webMAN Commands - Unmounting Game..." : "webMAN Commands - Successfully Unmounted Game";
                // Old MainWindow.cs:1000 and :1002.
                case "Launch":
                    return busy ? "webMAN Commands - Launching Game..." : "webMAN Commands - Successfully Launched Game.";
                default:
                    return null;
            }
        }
    }
}

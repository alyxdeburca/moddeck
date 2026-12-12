namespace ArisenStudio.Runtime
{
    /// <summary>
    /// Tooltip texts copied verbatim from the old Windows app's Designer files. These are pure constants: no UI, no I/O.
    /// None of the texts has a key in Localization/EnglishKeyTable.g.cs (the only key nearby is LABEL_UPLOAD_TO_IMGUR,
    /// which is the checkbox caption, not its tooltip), so they are literal English, as they are in the old app.
    /// Line breaks are the old "\r\n" pairs and must stay as they are.
    /// </summary>
    internal static class TooltipTexts
    {
        /// <summary>
        /// Old Forms/Windows/MainWindow.Designer.cs:6264-6265 (LabelSettingsForceInstallAnyRegions.ToolTip), warning icon.
        /// The old designer string is "Warning: ... aren\'t supported by the game" + "\r\n\r\nUse at your own risk!".
        /// </summary>
        public const string ForceInstallUnsupportedRegions =
            "Warning: You may have issues trying to use mods that aren't supported by the game" +
            "\r\n\r\nUse at your own risk!";

        /// <summary>
        /// Old Forms/Tools/XBOX/DashlaunchEditor.Designer.cs:114-115 (CheckBoxEnableLiveBlock.ToolTip).
        /// </summary>
        public const string DashlaunchLiveBlock =
            "if set to true, this will block the console from resolving LIVE related dns\r\n" +
            "if not set this value will be TRUE";

        /// <summary>
        /// Old Forms/Tools/PS3/TakeScreenshot.Designer.cs:182-183 and Forms/Tools/XBOX/TakeScreenshot.Designer.cs:182-183
        /// (CheckBoxUploadToImgur.ToolTip). The old text is a copy of the LIVE block text above and describes LIVE DNS,
        /// not Imgur. It is kept verbatim here to match the old app; see REPORT.md, open decision 1.
        /// </summary>
        public const string ScreenshotUploadToImgur =
            "if set to true, this will block the console from resolving LIVE related dns\r\n" +
            "if not set this value will be TRUE";
    }
}

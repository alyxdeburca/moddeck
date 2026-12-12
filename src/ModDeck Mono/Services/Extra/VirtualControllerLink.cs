using System;

namespace ArisenStudio.Services.Extra
{
    /// <summary>
    /// The webMAN "Virtual Controller" ribbon command. Opens one fixed page in the browser, as the old app did
    /// (old MainWindow.cs:1021-1026: Process.Start of "http://pad.aldostools.org/pad.html"). The address does not come from
    /// the console profile and no text from the user or the console is used in it. Every launch goes through
    /// <see cref="WebLinks" /> (Services/Extra/WebLinks.cs), which checks the link before it starts anything.
    /// Whether the page drives a controller on the console is unverified: needs hardware.
    /// </summary>
    public static class VirtualControllerLink
    {
        /// <summary>The page the old app opened (old MainWindow.cs:1024). The same text sits in the uncompiled RibbonGapHandlers.cs:32.</summary>
        public const string PadPageUrl = "http://pad.aldostools.org/pad.html";

        /// <summary>
        /// Returns the checked link for the pad page. Returns false only if the link check refuses it, which the fixed text
        /// never triggers; the self-check pins this.
        /// </summary>
        public static bool TryGetUri(out Uri uri)
        {
            return WebLinks.TryGetWebUri(PadPageUrl, out uri);
        }

        /// <summary>
        /// The enable rule for the command: a connected PS3. Old MainWindow.cs:10321 enables the webMAN group only when
        /// IsConsoleConnected and Platform is PS3, and the item has no enable of its own.
        /// </summary>
        public static bool IsEnabled(bool connected, bool isPs3)
        {
            return connected && isPs3;
        }

        /// <summary>Opens the pad page in the default browser through the default launcher. Returns false when refused or the start fails.</summary>
        public static bool Open()
        {
            return WebLinks.OpenWebLink(PadPageUrl);
        }

        /// <summary>Opens the pad page through the given launcher (self-checks pass a recording one). Null is refused.</summary>
        public static bool OpenWith(WebLinks.Launcher launcher)
        {
            if (launcher == null)
            {
                throw new ArgumentNullException("launcher");
            }

            return launcher.OpenWebLink(PadPageUrl);
        }
    }
}

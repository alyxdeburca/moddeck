using System;

namespace ArisenStudio.Shell.Wiring
{
    /// <summary>
    /// The decision behind the ribbon Downloads Folder picker, kept free of dialogs so it can be checked offline.
    /// Old MainWindow.ButtonDownloadsFolder_ItemClick (MainWindow.cs:701-715): an empty result (cancel) does nothing; a
    /// picked folder that does not exist shows DIRECTORY_NOT_EXIST and stops; any other folder is accepted.
    /// </summary>
    internal static class FolderPickRules
    {
        /// <summary>What the picker result means for the Downloads box.</summary>
        public enum PickOutcome
        {
            /// <summary>No folder was returned (the dialog was cancelled, or the path was empty).</summary>
            Cancelled,

            /// <summary>A folder was returned but it does not exist on disk.</summary>
            Missing,

            /// <summary>The folder exists and may be written to the Downloads box.</summary>
            Accepted
        }

        /// <summary>
        /// Classifies a picker result. <paramref name="directoryExists"/> is normally <c>Directory.Exists</c>; it is a
        /// parameter so tests can answer without touching the disk.
        /// </summary>
        /// <param name="picked">The folder the dialog returned, or null or empty when it was cancelled.</param>
        /// <param name="directoryExists">Answers whether a folder exists. Must not be null.</param>
        /// <returns>The outcome for the caller to act on.</returns>
        public static PickOutcome Decide(string picked, Func<string, bool> directoryExists)
        {
            if (directoryExists == null)
            {
                throw new ArgumentNullException("directoryExists");
            }
            if (string.IsNullOrEmpty(picked))
            {
                return PickOutcome.Cancelled;
            }
            return directoryExists(picked) ? PickOutcome.Accepted : PickOutcome.Missing;
        }
    }
}

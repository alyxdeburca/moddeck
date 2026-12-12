using System;
using System.IO;

namespace ArisenStudio.Io
{
    /// <summary>
    /// Chooses the default local folder for the file dialogs. The first usable value wins: the Desktop folder when it
    /// exists, then the home folder when it exists, then the ApplicationData folder when it exists, then the current folder. Only rooted paths count, so a relative or
    /// empty value never becomes the default. Nothing is created here, and a saved setting never passes through this
    /// class, so a saved value is never changed.
    /// </summary>
    public static class DefaultLocalFolder
    {
        /// <summary>
        /// Pure choice of the default folder. Pass the folders in and the existence test; nothing is read from the environment.
        /// Returns an empty string when no candidate is usable (the current folder is not rooted either).
        /// </summary>
        /// <param name="desktopFolder">The Desktop folder, or null or empty when the platform has none.</param>
        /// <param name="homeFolder">The user's home folder, or null or empty.</param>
        /// <param name="currentFolder">The current folder as an absolute path, or null or empty.</param>
        /// <param name="directoryExists">Tests whether a folder exists. It must not create anything.</param>
        /// <returns>The chosen folder, or an empty string.</returns>
        public static string Resolve(string desktopFolder, string homeFolder, string currentFolder, Func<string, bool> directoryExists)
        {
            return Resolve(desktopFolder, homeFolder, null, currentFolder, directoryExists);
        }

        /// <summary>D-26: the same choice with the ApplicationData step: Desktop, Home, ApplicationData, then Current.</summary>
        /// <param name="applicationDataFolder">The platform ApplicationData folder, or null.</param>
        public static string Resolve(string desktopFolder, string homeFolder, string applicationDataFolder, string currentFolder, Func<string, bool> directoryExists)
        {
            if (directoryExists == null)
            {
                throw new ArgumentNullException("directoryExists");
            }

            if (IsExistingRootedFolder(desktopFolder, directoryExists))
            {
                return desktopFolder;
            }

            if (IsExistingRootedFolder(homeFolder, directoryExists))
            {
                return homeFolder;
            }

            if (IsExistingRootedFolder(applicationDataFolder, directoryExists))
            {
                return applicationDataFolder;
            }

            return IsRooted(currentFolder) ? currentFolder : string.Empty;
        }

        /// <summary>
        /// The default folder for this machine and user, read from the environment. Never throws and never creates a folder.
        /// </summary>
        /// <returns>An absolute folder path, or an empty string when nothing is usable.</returns>
        public static string Current()
        {
            string desktop = FolderOrEmpty(Environment.SpecialFolder.Desktop);
            string home = FolderOrEmpty(Environment.SpecialFolder.UserProfile);
            string appData = FolderOrEmpty(Environment.SpecialFolder.ApplicationData);
            string current = null;

            try
            {
                current = Path.GetFullPath(Directory.GetCurrentDirectory());
            }
            catch (Exception)
            {
                // Resolve treats a null current folder as not usable.
                current = null;
            }

            return Resolve(desktop, home, appData, current, Directory.Exists);
        }

        private static string FolderOrEmpty(Environment.SpecialFolder folder)
        {
            try
            {
                return Environment.GetFolderPath(folder) ?? string.Empty;
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        private static bool IsExistingRootedFolder(string folder, Func<string, bool> directoryExists)
        {
            return IsRooted(folder) && directoryExists(folder);
        }

        private static bool IsRooted(string path)
        {
            return !string.IsNullOrWhiteSpace(path) && Path.IsPathRooted(path);
        }
    }
}

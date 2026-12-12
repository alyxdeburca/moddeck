using System;
using System.IO;

namespace ArisenStudio.Services.Extra
{
    /// <summary>
    /// Chooses the module name for Xbox Add to Modules. Pure: no dialogs, no console, no settings.
    /// Old app: Forms/Windows/MainWindow.cs:4272-4281. Answering "No" to the rename question keeps the console file name.
    /// Answering "Yes" uses the typed name; a blank or cancelled name is refused (the caller shows the warning).
    /// D-135: the rename prompt starts with the file name WITHOUT its extension, and the extension is put back
    /// automatically when the typed name does not already end with it.
    /// </summary>
    internal static class AddToModulesName
    {
        /// <summary>
        /// The text the rename prompt starts with: the file name without its extension (default.xex gives default).
        /// </summary>
        public static string DefaultRenameText(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return string.Empty;
            }

            return Path.GetFileNameWithoutExtension(fileName);
        }

        /// <summary>
        /// Returns true and the module name when a name can be chosen, or false when the caller must refuse.
        /// </summary>
        /// <param name="renameRequested">True when the user answered Yes to the rename question.</param>
        /// <param name="fileName">The console file name, for example default.xex. Kept as it is (not trimmed).</param>
        /// <param name="typedName">The name typed after Yes. Null when the prompt was cancelled. Trimmed when used.</param>
        /// <param name="moduleName">The chosen module name, or null when refused.</param>
        public static bool TryResolve(bool renameRequested, string fileName, string typedName, out string moduleName)
        {
            moduleName = null;

            if (!renameRequested)
            {
                if (string.IsNullOrWhiteSpace(fileName))
                {
                    return false;
                }

                moduleName = fileName;
                return true;
            }

            if (string.IsNullOrWhiteSpace(typedName))
            {
                return false;
            }

            string name = typedName.Trim();
            string extension = Path.GetExtension(fileName ?? string.Empty);
            if (!name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                name += extension;
            }

            moduleName = name;
            return true;
        }
    }
}

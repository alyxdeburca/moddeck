using System;
using System.Collections.Generic;
using System.Globalization;
using ArisenStudio.Models.Database;

namespace ArisenStudio.Forms.Dialogs.Details
{
    /// <summary>
    /// Pure rules behind the header and per-file buttons of HomebrewDialog and ResourceDialog. Nothing here reads a
    /// settings object, a console or a form: the caller passes the flags in, so the self-checks can call every rule
    /// directly. Each rule cites the old file it was taken from.
    /// </summary>
    internal static class DetailDialogRules
    {
        /// <summary>
        /// Header Install is enabled when the item has at least one download file and either a console is connected or
        /// the USB install flag is set. Pass the game-mod flag (InstallGameModsToUsbDevice) for Homebrew and the resource
        /// flag (InstallResourcesToUsbDevice) for Resource, as the old forms did.
        /// Old: HomebrewDialog.cs:69 and ResourceDialog.cs:68. The file-count guard is new; the old form had none.
        /// </summary>
        public static bool HeaderInstallEnabled(int fileCount, bool consoleConnected, bool usbInstallFlag)
        {
            return fileCount > 0 && (consoleConnected || usbInstallFlag);
        }

        /// <summary>
        /// Per-file Install is shown when a console is connected or the category USB install flag is set. Pass the
        /// homebrew flag (InstallHomebrewToUsbDevice) for Homebrew and the resource flag for Resource.
        /// Old: DownloadFileItem.cs:60-75 (the old row hid the install icon in that case).
        /// </summary>
        public static bool RowInstallVisible(bool consoleConnected, bool usbInstallFlag)
        {
            return consoleConnected || usbInstallFlag;
        }

        /// <summary>
        /// Per-file Install sends Uninstall when the item is recorded as installed, otherwise Install.
        /// Old: DownloadFileItem.cs:98-110 (ImageInstall_Click). The header buttons never uninstall:
        /// HomebrewDialog.cs:570-577 and ResourceDialog.cs:127-130 always send InstallMods.
        /// </summary>
        public static TransferType RowInstallTransfer(bool installed)
        {
            return installed ? TransferType.UninstallMods : TransferType.InstallMods;
        }

        /// <summary>
        /// The file the header Download and Install of HomebrewDialog use: the last file of the list.
        /// Old: HomebrewDialog.cs:125 and 130 (DownloadFiles.Last()). Returns null for an empty or null list.
        /// </summary>
        public static DownloadFiles LatestFile(IList<DownloadFiles> files)
        {
            return files != null && files.Count > 0 ? files[files.Count - 1] : null;
        }

        /// <summary>
        /// True when the header Download and Install of ResourceDialog must ask which file to use.
        /// Old: ModItemData.GetDownloadFiles (ModItemData.cs:130-141) lists the files only when there are two or more.
        /// </summary>
        public static bool NeedsFilePicker(int fileCount)
        {
            return fileCount > 1;
        }

        /// <summary>
        /// The text value the picker stores for a file index. Invariant culture, so the value is the same on every machine.
        /// </summary>
        public static string PickerValue(int index)
        {
            return index.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Reads a picker value back to an index in [0, fileCount). Returns false for anything else: null, empty, signs,
        /// spaces, letters, decimals or an index out of range. NumberStyles.None rejects "+1" and " 1".
        /// </summary>
        public static bool TryParsePickerValue(string value, int fileCount, out int index)
        {
            index = -1;
            int parsed;
            if (value == null || !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out parsed))
            {
                return false;
            }
            if (parsed < 0 || parsed >= fileCount)
            {
                return false;
            }
            index = parsed;
            return true;
        }
    }
}

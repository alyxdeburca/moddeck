using System;
using System.Globalization;

namespace ArisenStudio.Services
{
    /// <summary>
    /// Pure text helpers for the PS3 Backup Files Manager. No file, console or dialog access, so they can be checked with
    /// canned input. Each method names the old line it reproduces (Forms/Tools/PS3/BackupFilesManager.cs in the old tree).
    /// English texts are the en_US resource values where the old code used a resource key; the others are the literal
    /// strings the old code had. The forms still localise through ToolFormSupport.Lookup.
    /// </summary>
    public static class Ps3ToolText
    {
        /// <summary>Old BackupFilesManager.cs:58 (grid) and :87 (detail pane): text when the local file is missing.</summary>
        public const string NoFileExists = "No File Exists";

        private static readonly string[] SizeUnits = { "B", "KB", "MB", "GB", "TB", "PB", "EB" };

        /// <summary>
        /// File size text for a backup (old BackupFilesManager.cs:52-58). "No File Exists" when the local file is missing;
        /// when <paramref name="formatted" /> is true (Settings.UseFormattedFileSizes) the Humanizer ByteSize text;
        /// otherwise the byte count, a space and <paramref name="bytesWord" /> (the LABEL_BYTES text, "Bytes" in English).
        /// The formatted output is UNVERIFIED against the real Humanizer package: the unit list and the "#.##" format follow
        /// the project shim (Shims/Humanizer.cs, ByteSize).
        /// </summary>
        public static string BackupSizeText(bool localFileExists, long bytes, bool formatted, string bytesWord)
        {
            if (!localFileExists)
            {
                return NoFileExists;
            }

            if (!formatted)
            {
                return bytes.ToString(CultureInfo.CurrentCulture) + " " + bytesWord;
            }

            return HumanizeBytes(bytes);
        }

        /// <summary>
        /// Shim-equivalent of ByteSize.Humanize(): divide by 1024 until the value is below 1024 or the unit is EB,
        /// then format with "#.##" in the current culture. Zero is "0 B".
        /// </summary>
        public static string HumanizeBytes(long bytes)
        {
            double value = bytes;
            int unit = 0;

            while (Math.Abs(value) >= 1024 && unit < SizeUnits.Length - 1)
            {
                value /= 1024;
                unit++;
            }

            return value.ToString("0.##", CultureInfo.CurrentCulture) + " " + SizeUnits[unit];
        }

        /// <summary>
        /// Created-on text (old BackupFilesManager.cs:59 in the grid and :88 in the detail pane): local time, then the
        /// default DateTime.ToString() of the current culture.
        /// </summary>
        public static string CreatedOnText(DateTime createdDate)
        {
            return createdDate.ToLocalTime().ToString();
        }

        /// <summary>
        /// Warning for a missing local file (old BackupFilesManager.cs:95, a message box shown on selection).
        /// The text is kept verbatim from the old code, including its typos ("choose the locate", "orginal").
        /// </summary>
        public static string MissingLocalFileWarning(string fileName, string gameTitle, string localPath)
        {
            return "Local file: " + fileName + " for game: " + gameTitle + " can't be found at path: " + localPath + ".\n\n"
                + "If you have moved this file then edit the backup and choose the locate the file, otherwise re-install your game update and backup the orginal game file again.";
        }

        /// <summary>Old BackupFilesManager.cs:167 (backup success).</summary>
        public static string BackupSuccessText(string fileName, string installPath)
        {
            return "Successfully backed up file " + fileName + " from " + installPath + ".";
        }

        /// <summary>Old BackupFilesManager.cs:172 (backup failure). The old code appends no exception text.</summary>
        public static string BackupFailedText()
        {
            return "There was a problem downloading the file. Make sure the file exists on your console.";
        }

        /// <summary>Old BackupFilesManager.cs:190 (restore success).</summary>
        public static string RestoreSuccessText(string fileName, string installPath)
        {
            return "Successfully restored file: " + fileName + " to path: " + installPath;
        }

        /// <summary>Old BackupFilesManager.cs:195 (restore failure). The old code appends no exception text.</summary>
        public static string RestoreFailedText()
        {
            return "There was an issue restoring this file. Make sure the file exists on your computer and try again.";
        }
    }
}

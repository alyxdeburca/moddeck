using System;

namespace ArisenStudio.Services.Extra
{
    /// <summary>
    /// Pure text rule for the Xbox 360 "launch.ini File Path" and "Aurora Folder Path" boxes (ledger MW2-060, MW2-061).
    /// Old MainWindow.cs:5407-5435 dropped leading backslashes and rewrote the drive prefix to "Hdd:\". Both branches of
    /// the old ternary were identical. No file, network or process access.
    /// UNVERIFIED: not compiled or run on this host (no Mono).
    /// </summary>
    internal static class XboxPathNormaliser
    {
        private const string HddPrefix = @"Hdd:\";
        private const string HddPrefixUpper = @"HDD:\";

        /// <summary>
        /// Normalises a console path typed into an Xbox 360 path box.
        /// </summary>
        /// <param name="text">The committed text. Null or blank is returned unchanged; the caller handles the empty case.</param>
        /// <param name="auroraPath">
        /// The Aurora folder path. Its first three characters are the drive that is rewritten (old MainWindow.cs:5417 and :5431).
        /// Null or shorter than three characters skips that step. The old code threw there instead (see the report).
        /// </param>
        /// <returns>The normalised path.</returns>
        public static string NormaliseHddPrefix(string text, string auroraPath)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return text;
            }
            string value = text.TrimStart('\\');
            string drive = AuroraDrive(auroraPath);
            if (drive != null)
            {
                value = value.Replace(drive + @":\", HddPrefix);
            }
            return value.Replace(HddPrefixUpper, HddPrefix);
        }

        /// <summary>The first three characters of the Aurora path, or null when the path is null or shorter than three.</summary>
        public static string AuroraDrive(string auroraPath)
        {
            if (auroraPath == null || auroraPath.Length < 3)
            {
                return null;
            }
            return auroraPath.Substring(0, 3);
        }
    }
}

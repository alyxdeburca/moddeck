using System;
using System.Collections.Generic;
using System.Globalization;

namespace ArisenStudio.Runtime
{
    /// <summary>
    /// Names and retention rule for the start-up log archives in UserFolders.Logs. Pure: no file system, no clock
    /// (the caller passes the time), no UI. An archive is a file named arisen-studio-YYYYMMDD-HHmmss.log, where the stamp
    /// is local time when the archive was made. Any other name, including latest.log, is never an archive and is never
    /// returned for pruning. Old app: NLog kept 7 zipped daily archives (Program.cs:71-73), so the same count is kept here.
    /// New type; nothing was compiled or run.
    /// </summary>
    internal static class LogRetentionPlanner
    {
        /// <summary>How many archives are kept after pruning. Old app: MaxArchiveFiles = 7 (Program.cs:73).</summary>
        internal const int MaxArchives = 7;

        /// <summary>The file the app writes to. Never an archive.</summary>
        internal const string CurrentLogName = "latest.log";

        private const string Prefix = "arisen-studio-";
        private const string Suffix = ".log";
        private const string StampFormat = "yyyyMMdd-HHmmss";
        private const int StampLength = 15;

        /// <summary>
        /// The archive file name for a local time, for example arisen-studio-20261122-173005.log.
        /// </summary>
        internal static string ArchiveNameFor(DateTime localTime)
        {
            return Prefix + localTime.ToString(StampFormat, CultureInfo.InvariantCulture) + Suffix;
        }

        /// <summary>
        /// Reads the stamp from an archive name. Returns false for any name that is not exactly the archive pattern with a
        /// real date and time (so "arisen-studio-2026-11-22.log", "latest.log" and "arisen-studio-20261322-000000.log" are false).
        /// </summary>
        internal static bool TryParseArchiveName(string fileName, out DateTime stamp)
        {
            stamp = default(DateTime);
            if (string.IsNullOrEmpty(fileName))
            {
                return false;
            }
            if (fileName.Length != Prefix.Length + StampLength + Suffix.Length)
            {
                return false;
            }
            if (!fileName.StartsWith(Prefix, StringComparison.Ordinal) || !fileName.EndsWith(Suffix, StringComparison.Ordinal))
            {
                return false;
            }

            string text = fileName.Substring(Prefix.Length, StampLength);
            return DateTime.TryParseExact(text, StampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out stamp);
        }

        /// <summary>
        /// The archive names to delete so that at most <paramref name="keep" /> archives remain. The newest archives by stamp
        /// are kept. Names that are not archives are ignored (never returned). A repeated name counts once.
        /// Returns the names oldest first; an empty list when nothing needs pruning.
        /// </summary>
        /// <param name="fileNames">File names only (no folder), for example from Directory.GetFiles plus Path.GetFileName.</param>
        /// <param name="keep">How many of the newest archives to keep. Zero keeps none.</param>
        internal static List<string> ArchivesToPrune(IEnumerable<string> fileNames, int keep)
        {
            if (fileNames == null)
            {
                throw new ArgumentNullException("fileNames");
            }
            if (keep < 0)
            {
                throw new ArgumentOutOfRangeException("keep", "keep must be zero or more.");
            }

            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            List<KeyValuePair<DateTime, string>> archives = new List<KeyValuePair<DateTime, string>>();
            foreach (string name in fileNames)
            {
                DateTime stamp;
                if (TryParseArchiveName(name, out stamp) && seen.Add(name))
                {
                    archives.Add(new KeyValuePair<DateTime, string>(stamp, name));
                }
            }

            // Newest first; equal stamps (only possible with different names) ordered by name so the result is stable.
            archives.Sort((a, b) =>
            {
                int byStamp = b.Key.CompareTo(a.Key);
                return byStamp != 0 ? byStamp : string.CompareOrdinal(b.Value, a.Value);
            });

            List<string> prune = new List<string>();
            for (int i = archives.Count - 1; i >= keep; i--)
            {
                prune.Add(archives[i].Value);
            }
            return prune;
        }

        /// <summary>
        /// An archive name for <paramref name="localTime" /> that <paramref name="exists" /> reports as free. When the name
        /// is taken (two archives in the same second), the time moves forward one second at a time, so the name keeps the pattern.
        /// Gives up after 1000 tries and returns the last name tried; the caller's move then fails and is caught.
        /// </summary>
        /// <param name="localTime">The time to stamp the archive with.</param>
        /// <param name="exists">Returns true when a file with this name already exists in the Logs folder.</param>
        internal static string NextFreeArchiveName(DateTime localTime, Func<string, bool> exists)
        {
            if (exists == null)
            {
                throw new ArgumentNullException("exists");
            }

            DateTime stamp = localTime;
            string name = ArchiveNameFor(stamp);
            for (int tries = 0; tries < 1000 && exists(name); tries++)
            {
                stamp = stamp.AddSeconds(1);
                name = ArchiveNameFor(stamp);
            }
            return name;
        }
    }
}

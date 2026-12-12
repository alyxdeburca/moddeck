using System;
using System.Globalization;
using System.IO;
using ArisenStudio.Io;

namespace ArisenStudio.Services.Extra
{
    /// <summary>
    /// Local file handling for an Xbox 360 profile file that is added with "Add Profile Details" in the Game Save Resigner
    /// (old GameSaveResigner.MenuItemAddProfileDetails_ItemClick, GameSaveResigner.cs:167-192: the backup copy is at :177-181).
    /// The old LoadProfile also read the profile's ids with the closed Isolib Stfs class (GameSaveResigner.cs:298-315). That
    /// read is NOT here. It needs an STFS reader, which is decision D2. This class only builds paths, checks names and copies
    /// the backup file. Paths are built with Path.Combine, so no separator is written by hand.
    /// </summary>
    public static class XboxProfileFiles
    {
        /// <summary>
        /// The most backups of one profile that can share one timestamp. Past this the copy fails instead of looping.
        /// </summary>
        public const int MaximumCopiesPerSecond = 1000;

        // The same list on every OS, so a name that is valid here is also valid on Windows.
        private static readonly char[] ForbiddenNameCharacters = { '/', '\\', ':', '*', '?', '"', '<', '>', '|', '\0' };

        /// <summary>
        /// Returns the file name at the end of a path. Both kinds of separator are accepted, so a Windows path also works on Linux.
        /// Returns an empty string when the path ends in a separator.
        /// No caller in this draft. Both separators are split, so a Linux-native name that holds a backslash is cut at it:
        /// use this only for Windows-style paths.
        /// </summary>
        public static string FileNameOf(string path)
        {
            if (path == null)
            {
                throw new ArgumentNullException("path");
            }

            return Path.GetFileName(path.Replace('\\', '/'));
        }

        /// <summary>
        /// True when the name can be used as one folder name and one file name. It must not be empty, must not be "." or "..",
        /// must not hold a separator or a forbidden character, and must not end in a dot or a space.
        /// </summary>
        public static bool IsSafeName(string name)
        {
            // One shared name check first (D-79): SafePath.IsSafeChildName. The Xbox checks below stay on top.
            if (!SafePath.IsSafeChildName(name))
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(name) || name == "." || name == "..")
            {
                return false;
            }

            if (name.EndsWith(".", StringComparison.Ordinal) || name.EndsWith(" ", StringComparison.Ordinal))
            {
                return false;
            }

            return name.IndexOfAny(ForbiddenNameCharacters) < 0;
        }

        /// <summary>
        /// The folder of one profile: profilesFolder, then name. The old code made the same folder as UserFolders.XboxProfiles + name + "\"
        /// (GameSaveResigner.cs:177). The result has no trailing separator. Throws ArgumentException when the name is not safe.
        /// </summary>
        public static string ProfileFolder(string profilesFolder, string name)
        {
            if (string.IsNullOrEmpty(profilesFolder))
            {
                throw new ArgumentException("The profiles folder is empty.", "profilesFolder");
            }

            RequireSafeName(name);

            return Path.Combine(profilesFolder, name);
        }

        /// <summary>
        /// The file name of a backup, with the old naming: the profile file name, then yyyyMMddHHmmss, then ".bak"
        /// (GameSaveResigner.cs:178 and :181). Copy 1 has no suffix. Copy 2 and later get "_2", "_3" and so on before ".bak",
        /// so a second backup in the same second does not overwrite the first.
        /// </summary>
        public static string BackupFileName(string name, DateTime when, int copy)
        {
            RequireSafeName(name);

            if (copy < 1 || copy > MaximumCopiesPerSecond)
            {
                throw new ArgumentOutOfRangeException("copy");
            }

            // Invariant culture on purpose: the old code used the current culture (GameSaveResigner.cs:181), so a name could differ by machine.
            string stamp = when.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);

            if (copy == 1)
            {
                return name + stamp + ".bak";
            }

            return name + stamp + "_" + copy.ToString(CultureInfo.InvariantCulture) + ".bak";
        }

        /// <summary>
        /// The full path of one backup: the profile folder, then the backup file name.
        /// </summary>
        public static string BackupPath(string profilesFolder, string name, DateTime when, int copy)
        {
            return Path.Combine(ProfileFolder(profilesFolder, name), BackupFileName(name, when, copy));
        }

        /// <summary>
        /// Copies sourceFile into the profile folder under the old backup name and returns the path written.
        /// It never overwrites. The old code used File.Copy(source, target) without the overwrite flag (GameSaveResigner.cs:181), so a
        /// second copy in the same second threw and LoadProfile was not reached. Here the loop picks the next free suffix from the
        /// File.Exists check; a file created between that check and the copy still makes File.Copy throw IOException (no retry).
        /// Throws FileNotFoundException when sourceFile does not exist, and ArgumentException when the name is not safe.
        /// </summary>
        public static string CreateBackup(string sourceFile, string profilesFolder, string name, DateTime when)
        {
            if (string.IsNullOrEmpty(sourceFile))
            {
                throw new ArgumentException("The source file is empty.", "sourceFile");
            }

            string folder = ProfileFolder(profilesFolder, name);

            if (!File.Exists(sourceFile))
            {
                throw new FileNotFoundException("The profile file was not found.", sourceFile);
            }

            Directory.CreateDirectory(folder);

            for (int copy = 1; copy <= MaximumCopiesPerSecond; copy++)
            {
                string target = Path.Combine(folder, BackupFileName(name, when, copy));

                if (File.Exists(target))
                {
                    continue;
                }

                // The two-argument overload does not overwrite: a file created since the check above makes it throw.
                File.Copy(sourceFile, target, false);
                return target;
            }

            throw new IOException("No free backup name is left for the profile " + name + " in " + folder + ".");
        }

        private static void RequireSafeName(string name)
        {
            if (!IsSafeName(name))
            {
                throw new ArgumentException("The profile name is not a safe file name: " + name, "name");
            }
        }
    }
}

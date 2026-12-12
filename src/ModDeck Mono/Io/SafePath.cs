using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace ArisenStudio.Io
{
    /// <summary>
    /// Thrown when a name from remote data or an archive entry is not a safe single folder or file name, or when a path
    /// would leave the folder it has to stay in. The message names at most one offending segment and never the full path.
    /// </summary>
    public sealed class UnsafePathException : ArgumentException
    {
        /// <summary>
        /// Create the exception with a message that is safe to show to the user.
        /// </summary>
        /// <param name="message"> The reason. </param>
        public UnsafePathException(string message) : base(message)
        {
        }
    }

    /// <summary>
    /// Keeps paths built from remote names (mods, trainers, saves, packages) and archive entry names inside the folder
    /// they belong to. Path arithmetic only: nothing is created, read or deleted, except <see cref="ExtractArchive" />,
    /// which writes files only under its target folder.
    /// Rules, the same on Windows and Linux so that a name behaves the same on both:
    /// - A segment is refused when it is null, empty or white space; when it has no character other than dots and spaces
    ///   ('.', '..', '...', ' .. ' are refused; '...ok' and 'a.' are ordinary names); when it contains '/', '\', ':', a
    ///   control character, or a character in Path.GetInvalidFileNameChars() for the running OS; or when its stem is a
    ///   Windows device name (CON, NUL, COM1 to COM9, LPT1 to LPT9, with or without an extension).
    /// - A trailing dot or space is kept. Windows drops it, so 'a.' and 'a' name the same folder there. That is a collision,
    ///   not an escape, and it is left as it is.
    /// - Unicode is kept as it is. Only the ASCII full stop is a dot; a full-width full stop is an ordinary character.
    /// - Case: Windows compares paths ignoring case; every other platform compares them ordinally.
    /// </summary>
    public static class SafePath
    {
        private const int MaxSegmentInMessage = 64;

        /// <summary>The most entries a zip archive may hold before anything is extracted (D-104).</summary>
        public const int MaxArchiveEntries = 100000;

        /// <summary>The most uncompressed bytes a zip archive may expand to, 32 GiB (D-104).</summary>
        public const long MaxArchiveUncompressedBytes = 32L * 1024 * 1024 * 1024;

        private static readonly char[] DotAndSpace = { '.', ' ' };
        private static readonly char[] InvalidFileChars = Path.GetInvalidFileNameChars();
        private static readonly HashSet<string> DeviceNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
            // D-06 (CONFIRM YES): the console device names and the superscript COM/LPT names Windows also reserves.
            "CONIN$", "CONOUT$",
            "COM\u00B9", "COM\u00B2", "COM\u00B3", "LPT\u00B9", "LPT\u00B2", "LPT\u00B3"
        };

        private static StringComparison Comparison
        {
            get { return Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal; }
        }

        /// <summary>
        /// Join names under a root folder and return the full path, with no trailing separator. Each name is checked first
        /// (see the class notes), and the joined result must lie strictly inside the root.
        /// </summary>
        /// <param name="root"> The folder the path must stay inside. </param>
        /// <param name="segments"> The names to join, one per folder level. </param>
        /// <returns> The full path of the child. </returns>
        /// <exception cref="UnsafePathException"> A name is unsafe, or the path would leave the root. </exception>
        public static string ChildPath(string root, params string[] segments)
        {
            string canonicalRoot = Canonical(root, "root");

            if (segments == null || segments.Length == 0)
            {
                throw new UnsafePathException("No path segments were given.");
            }

            string current = canonicalRoot;
            foreach (string segment in segments)
            {
                ThrowIfUnsafeSegment(segment);
                current = Path.Combine(current, segment);
            }

            string full = Canonical(current, "segments");
            if (!IsInside(canonicalRoot, full))
            {
                throw new UnsafePathException("The path would leave the allowed folder.");
            }

            return full;
        }

        /// <summary>
        /// Whether a single name is safe to use as one folder or file name. Never throws.
        /// </summary>
        /// <param name="name"> The name to check. </param>
        /// <returns> True when the name is safe. </returns>
        public static bool IsSafeChildName(string name)
        {
            return SegmentProblem(name) == null;
        }

        /// <summary>
        /// Whether a path may be handed to the shell (Explorer, xdg-open): an absolute path of at most 4096 characters with no
        /// control character and no double quote. Path arithmetic only; the path is not read. Never throws.
        /// </summary>
        /// <param name="path"> The path. </param>
        /// <returns> True when the path may be handed to the shell. </returns>
        public static bool IsSafeShellPath(string path)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path) || path.Length > 4096 || !Path.IsPathRooted(path))
                {
                    return false;
                }

                foreach (char c in path)
                {
                    if (c < ' ' || c == '"')
                    {
                        return false;
                    }
                }

                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        /// <summary>
        /// Clean a remote name so that <see cref="ChildPath" /> accepts it. Removes separators, colons, control characters
        /// and the characters a file name cannot hold on the running OS, as the old RemoveInvalidChars did, plus the colon and
        /// backslash that it kept on Linux. Dots are kept, so a name that is only dots is still refused later.
        /// </summary>
        /// <param name="name"> The raw name. </param>
        /// <returns> The cleaned name; empty for null. </returns>
        public static string CleanSegment(string name)
        {
            if (name == null)
            {
                return string.Empty;
            }

            StringBuilder kept = new StringBuilder(name.Length);
            foreach (char c in name)
            {
                if (c < ' ' || c == '/' || c == '\\' || c == ':' || Array.IndexOf(InvalidFileChars, c) >= 0)
                {
                    continue;
                }

                kept.Append(c);
            }

            return kept.ToString();
        }

        /// <summary>
        /// Check that a path lies strictly inside a root folder and return its full form. Use it on a path that is already
        /// built, before it is written to or deleted.
        /// </summary>
        /// <param name="root"> The folder the path must stay inside. </param>
        /// <param name="path"> The path to check. </param>
        /// <returns> The full path. </returns>
        /// <exception cref="UnsafePathException"> The path is the root, a parent of it, or outside it. </exception>
        public static string EnsureUnderRoot(string root, string path)
        {
            string canonicalRoot = Canonical(root, "root");
            string canonicalPath = Canonical(path, "path");

            if (!IsInside(canonicalRoot, canonicalPath))
            {
                throw new UnsafePathException("The path is not inside the allowed folder.");
            }

            return canonicalPath;
        }

        /// <summary>
        /// The full path of an archive entry under a target folder. Both kinds of slash are accepted and a trailing slash
        /// (a folder entry) is removed. Refused: a rooted name, a drive-letter name, and any segment that is empty,
        /// dot-only or otherwise unsafe.
        /// </summary>
        /// <param name="targetDir"> The folder the archive is extracted into. </param>
        /// <param name="entryName"> The entry name as stored in the archive. </param>
        /// <returns> The full path of the entry (for a folder entry, the folder). </returns>
        /// <exception cref="UnsafePathException"> The entry name is not safe. </exception>
        public static string SafeEntryPath(string targetDir, string entryName)
        {
            string canonicalTarget = Canonical(targetDir, "targetDir");

            if (entryName == null)
            {
                throw new ArgumentNullException("entryName");
            }

            string normalized = entryName.Replace('\\', '/');
            if (normalized.Length == 0)
            {
                throw new UnsafePathException("The archive entry has no name.");
            }

            if (normalized[0] == '/')
            {
                throw new UnsafePathException("The archive entry name is rooted (it starts with a separator).");
            }

            if (normalized.EndsWith("/", StringComparison.Ordinal))
            {
                normalized = normalized.Substring(0, normalized.Length - 1);
            }

            string[] parts = normalized.Split('/');
            if (IsDriveLetter(parts[0]))
            {
                throw new UnsafePathException("The archive entry name starts with a drive letter, in segment " + Quote(parts[0]) + ".");
            }

            string current = canonicalTarget;
            foreach (string part in parts)
            {
                ThrowIfUnsafeSegment(part);
                current = Path.Combine(current, part);
            }

            string full = Canonical(current, "entryName");
            if (!IsInside(canonicalTarget, full))
            {
                throw new UnsafePathException("The archive entry would leave the target folder.");
            }

            return full;
        }

        /// <summary>
        /// Whether a folder may be deleted recursively. Refused: the root itself, a parent of the root, anything outside the
        /// root, a file system root, the user's home folder, and a parent of the home folder. When the home folder cannot be
        /// found, every path is refused. Never throws.
        /// </summary>
        /// <param name="root"> The downloads folder the delete must stay inside. </param>
        /// <param name="path"> The folder to delete. </param>
        /// <returns> True only when the delete is known to be inside the root and clear of the home folder. </returns>
        public static bool IsSafeToDeleteDirectory(string root, string path)
        {
            try
            {
                string canonicalRoot = Canonical(root, "root");
                string canonicalPath = Canonical(path, "path");

                if (string.Equals(canonicalPath, Path.GetPathRoot(canonicalPath), Comparison))
                {
                    return false;
                }

                if (string.Equals(canonicalPath, canonicalRoot, Comparison) || IsInside(canonicalPath, canonicalRoot))
                {
                    return false;
                }

                if (!IsInside(canonicalRoot, canonicalPath))
                {
                    return false;
                }

                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (string.IsNullOrWhiteSpace(home))
                {
                    return false;
                }

                string canonicalHome = Canonical(home, "home");
                return !string.Equals(canonicalPath, canonicalHome, Comparison) && !IsInside(canonicalPath, canonicalHome);
            }
            catch (Exception)
            {
                // A path that cannot be resolved is not known to be safe.
                return false;
            }
        }

        /// <summary>
        /// Returns why an archive is refused for its size, or null when it is within the limits: at most
        /// <see cref="MaxArchiveEntries" /> entries and at most <see cref="MaxArchiveUncompressedBytes" /> declared bytes.
        /// Never throws. The reason states the limit only.
        /// </summary>
        /// <param name="entryCount"> The number of entries in the archive. </param>
        /// <param name="declaredUncompressedBytes"> The sum of the uncompressed sizes the archive declares. </param>
        /// <returns> The reason, or null. </returns>
        public static string ArchiveLimitProblem(int entryCount, long declaredUncompressedBytes)
        {
            if (entryCount > MaxArchiveEntries)
            {
                return "the archive has more than 100,000 entries";
            }

            if (declaredUncompressedBytes > MaxArchiveUncompressedBytes)
            {
                return "the archive would expand to more than 32 GiB";
            }

            return null;
        }

        /// <summary>
        /// Extract a zip archive into a folder. The entry count and the declared size are checked against
        /// <see cref="ArchiveLimitProblem" /> and every entry name is checked with <see cref="SafeEntryPath" /> before the
        /// first file is written, so a refused archive or a bad entry writes nothing. While the files are written, the bytes
        /// actually read are counted too, so an archive whose declared sizes are too small is stopped at 32 GiB as well.
        /// Existing files are not overwritten (the same as ZipFile.ExtractToDirectory). Entries are written as regular files;
        /// no links are created.
        /// </summary>
        /// <param name="archiveFile"> The zip file. </param>
        /// <param name="targetDir"> The folder to extract into. </param>
        public static void ExtractArchive(string archiveFile, string targetDir)
        {
            string canonicalTarget = Canonical(targetDir, "targetDir");

            using (ZipArchive archive = ZipFile.OpenRead(archiveFile))
            {
                string limit = ArchiveLimitProblem(archive.Entries.Count, DeclaredUncompressedBytes(archive));
                if (limit != null)
                {
                    throw new UnsafePathException("The archive was refused: " + limit + ".");
                }

                List<string> destinations = new List<string>(archive.Entries.Count);
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    destinations.Add(SafeEntryPath(canonicalTarget, entry.FullName));
                }

                Directory.CreateDirectory(canonicalTarget);

                long written = 0;
                for (int i = 0; i < destinations.Count; i++)
                {
                    ZipArchiveEntry entry = archive.Entries[i];
                    string destination = destinations[i];

                    if (IsDirectoryEntry(entry.FullName))
                    {
                        Directory.CreateDirectory(destination);
                    }
                    else
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(destination));
                        written = CopyEntry(entry, destination, written);
                    }
                }
            }
        }

        // The sum of the declared uncompressed sizes, stopped as soon as it passes the limit so that it cannot overflow.
        private static long DeclaredUncompressedBytes(ZipArchive archive)
        {
            long total = 0;
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                if (entry.Length > MaxArchiveUncompressedBytes - total)
                {
                    return MaxArchiveUncompressedBytes + 1;
                }

                total += entry.Length;
            }

            return total;
        }

        // Writes one entry as a new file (it fails when the file exists, as ExtractToFile with overwrite false did). Returns
        // the running total of bytes written, and refuses when the total passes the limit.
        private static long CopyEntry(ZipArchiveEntry entry, string destination, long alreadyWritten)
        {
            long written = alreadyWritten;

            using (Stream source = entry.Open())
            using (FileStream target = new FileStream(destination, FileMode.CreateNew, FileAccess.Write))
            {
                byte[] buffer = new byte[81920];
                int read;

                while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                {
                    written += read;
                    if (written > MaxArchiveUncompressedBytes)
                    {
                        throw new UnsafePathException("The archive was refused: the archive expands to more than 32 GiB.");
                    }

                    target.Write(buffer, 0, read);
                }
            }

            return written;
        }

        // Returns why a single name is unsafe, or null when it is safe. Never throws.
        private static string SegmentProblem(string segment)
        {
            if (segment == null || segment.Trim().Length == 0)
            {
                return "the name is empty";
            }

            if (segment.Trim(DotAndSpace).Length == 0)
            {
                return "the name has only dots and spaces";
            }

            if (segment.IndexOfAny(InvalidFileChars) >= 0 || segment.IndexOf('/') >= 0 || segment.IndexOf('\\') >= 0 || segment.IndexOf(':') >= 0)
            {
                return "the name contains a separator, a colon or a character a file name cannot hold";
            }

            foreach (char c in segment)
            {
                if (c < ' ')
                {
                    return "the name contains a control character";
                }
            }

            int dot = segment.IndexOf('.');
            string stem = (dot >= 0 ? segment.Substring(0, dot) : segment).Trim(' ');
            if (DeviceNames.Contains(stem))
            {
                return "the name is a reserved Windows device name";
            }

            return null;
        }

        private static void ThrowIfUnsafeSegment(string segment)
        {
            string problem = SegmentProblem(segment);
            if (problem == null)
            {
                return;
            }

            string named = segment == null || segment.Trim().Length == 0 ? string.Empty : " " + Quote(segment);
            throw new UnsafePathException("Unsafe path segment" + named + ": " + problem + ".");
        }

        // The segment as it may appear in a message: shortened, with control characters shown as '?'.
        private static string Quote(string segment)
        {
            string shown = segment.Length > MaxSegmentInMessage ? segment.Substring(0, MaxSegmentInMessage) : segment;

            StringBuilder text = new StringBuilder(shown.Length + 2);
            text.Append('\'');
            foreach (char c in shown)
            {
                text.Append(c < ' ' ? '?' : c);
            }

            if (segment.Length > MaxSegmentInMessage)
            {
                text.Append("...");
            }

            text.Append('\'');
            return text.ToString();
        }

        // Full path with no trailing separator, unless it is a file system root. Throws for null or empty input.
        private static string Canonical(string path, string paramName)
        {
            if (path == null)
            {
                throw new ArgumentNullException(paramName);
            }

            if (path.Trim().Length == 0)
            {
                throw new ArgumentException("The path is empty.", paramName);
            }

            string full = Path.GetFullPath(path);
            if (full.Length > Path.GetPathRoot(full).Length)
            {
                full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }

            return full;
        }

        // True when canonicalPath is a proper descendant of canonicalRoot. Both must come from Canonical.
        private static bool IsInside(string canonicalRoot, string canonicalPath)
        {
            if (string.Equals(canonicalPath, canonicalRoot, Comparison))
            {
                return false;
            }

            char last = canonicalRoot[canonicalRoot.Length - 1];
            string prefix = last == Path.DirectorySeparatorChar || last == Path.AltDirectorySeparatorChar
                ? canonicalRoot
                : canonicalRoot + Path.DirectorySeparatorChar;

            return canonicalPath.StartsWith(prefix, Comparison);
        }

        private static bool IsDriveLetter(string part)
        {
            if (part.Length != 2 || part[1] != ':')
            {
                return false;
            }

            char letter = part[0];
            return (letter >= 'A' && letter <= 'Z') || (letter >= 'a' && letter <= 'z');
        }

        private static bool IsDirectoryEntry(string entryName)
        {
            char last = entryName[entryName.Length - 1];
            return last == '/' || last == '\\';
        }
    }
}

using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace ArisenStudio.Forms.Tools
{
    /// <summary>
    /// Pure file name, folder and delete rules for the screenshot tools (PS3 and Xbox 360). No WinForms, no settings and no
    /// disk access: the caller passes in whether a file exists. Shared by ScreenshotFormBase, so it sits next to it, the same
    /// way ToolFormSupport does.
    /// Old sources: Forms/Tools/XBOX/TakeScreenshot.cs:44-75 (folder, default name, file name), Extensions/StringExtensions.cs:45-53
    /// (RemoveInvalidChars), Extensions/IoExtensions.cs:58-71 (GetNextFileName: name, name-1, name-2 ...).
    /// The invalid-character set is the Windows set, written out, so the names come out the same on Linux and on Windows.
    /// </summary>
    public static class ScreenshotFilePaths
    {
        /// <summary>
        /// Extension of every saved screenshot.
        /// </summary>
        public const string Extension = ".bmp";

        private static readonly char[] InvalidNameChars = BuildInvalidNameChars();

        // The same set without the two separators, so a typed folder part survives until the extension is dropped (L1).
        private static readonly char[] InvalidPathChars = BuildInvalidPathChars();

        /// <summary>
        /// Folder for one platform's screenshots: &lt;appData&gt;/Screenshots/&lt;platformFolder&gt;, with no trailing separator.
        /// The old code added a literal backslash after it (TakeScreenshot.cs:48); that is not carried over.
        /// </summary>
        public static string FolderFor(string appDataPath, string platformFolder)
        {
            return Path.Combine(appDataPath, "Screenshots", platformFolder);
        }

        /// <summary>
        /// Remove every character that Windows does not allow in a file name (old RemoveInvalidChars, with the Windows set).
        /// </summary>
        public static string SanitizeName(string text)
        {
            return RemoveChars(text, InvalidNameChars);
        }

        /// <summary>
        /// Default name the old Xbox screenshot form used: "Screenshot-" plus MM/dd/yyyy HH:mm:ss with the invalid characters
        /// removed, so "/" and ":" disappear. Example: 2026-11-12 09:05:07 gives "Screenshot-11122026 090507".
        /// Original: TakeScreenshot.cs:53 (format) and :66 (RemoveInvalidChars).
        /// </summary>
        public static string OldStyleDefaultName(DateTime now)
        {
            return SanitizeName("Screenshot-" + now.ToString("MM/dd/yyyy HH:mm:ss", CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Default name used by both screenshot forms when the file name box is empty (D-216): "Screenshot-" plus
        /// yyyy-MM-dd_HH-mm-ss. Only letters, digits, "-" and "_" are used, so "/" and ":" never reach a Linux path.
        /// Example: 2026-11-12 09:05:07 gives "Screenshot-2026-11-12_09-05-07". Collisions are handled by NextFreePath (-1, -2).
        /// </summary>
        public static string DefaultName(DateTime now)
        {
            return "Screenshot-" + now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// The base file name (no folder, no extension) for the text in the file name box. An empty or blank box gives
        /// <paramref name="defaultName" />. An extension typed by the user is dropped (old TakeScreenshot.cs:56-59), and a typed
        /// folder part is dropped with it: "shot/x.png" gives "x", as the old code did. Only the invalid path characters are
        /// removed before the extension is found; then the name is cleaned fully, so the .NET path call cannot throw.
        /// A name that is empty after cleaning, or is a Windows device name (CON, NUL, COM1 ...), also gives
        /// <paramref name="defaultName" />: the old code wrote ".bmp" then, and a device name fails at file creation on Windows.
        /// </summary>
        public static string FileNameFromText(string typed, string defaultName)
        {
            if (string.IsNullOrWhiteSpace(typed))
            {
                return defaultName;
            }

            string name = RemoveChars(typed, InvalidPathChars).Replace('\\', '/');

            if (Path.HasExtension(name))
            {
                name = Path.GetFileNameWithoutExtension(name);
            }

            name = SanitizeName(name);

            if (string.IsNullOrWhiteSpace(name) || IsWindowsDeviceName(name))
            {
                return defaultName;
            }

            return name;
        }

        private static string RemoveChars(string text, char[] chars)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            return string.Join(string.Empty, text.Split(chars));
        }

        /// <summary>
        /// True for CON, PRN, AUX, NUL and COM1 to COM9 and LPT1 to LPT9, with any case, trailing spaces, or an extension.
        /// </summary>
        private static bool IsWindowsDeviceName(string name)
        {
            string upper = name.Trim().ToUpperInvariant();
            int dot = upper.IndexOf('.');

            if (dot >= 0)
            {
                upper = upper.Substring(0, dot);
            }

            if (upper == "CON" || upper == "PRN" || upper == "AUX" || upper == "NUL")
            {
                return true;
            }

            return upper.Length == 4
                && (upper.StartsWith("COM", StringComparison.Ordinal) || upper.StartsWith("LPT", StringComparison.Ordinal))
                && upper[3] >= '1' && upper[3] <= '9';
        }

        /// <summary>
        /// First path in <paramref name="folder" /> that is free: name.bmp, then name-1.bmp, name-2.bmp and so on.
        /// <paramref name="exists" /> says whether a full path is taken (File.Exists in the form; a set in the self-check).
        /// Original: IoExtensions.GetNextFileName (Extensions/IoExtensions.cs:58-71).
        /// </summary>
        public static string NextFreePath(string folder, string name, Func<string, bool> exists)
        {
            string candidate = Path.Combine(folder, name + Extension);
            int counter = 0;

            while (exists(candidate))
            {
                counter++;
                candidate = Path.Combine(folder, name + "-" + counter.ToString(CultureInfo.InvariantCulture) + Extension);
            }

            return candidate;
        }

        /// <summary>
        /// True only when <paramref name="candidate" /> is a file (not a folder) that sits directly in <paramref name="savedFolder" />,
        /// has the screenshot extension, and has no path tricks left in it after the full path is worked out. Used before any delete.
        /// It does not compare with the saved path; the form only ever passes the path it saved, and this rejects anything else.
        /// </summary>
        public static bool IsOwnScreenshot(string savedFolder, string candidate, Func<string, bool> isFile)
        {
            if (string.IsNullOrWhiteSpace(savedFolder) || string.IsNullOrWhiteSpace(candidate) || isFile == null)
            {
                return false;
            }

            try
            {
                string folder = Path.GetFullPath(savedFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string full = Path.GetFullPath(candidate);
                string parent = Path.GetDirectoryName(full);
                string fileName = Path.GetFileName(full);

                if (parent == null || folder.Length == 0 || !SameFolder(parent, folder))
                {
                    return false;
                }

                if (string.IsNullOrEmpty(fileName) || fileName == "." || fileName == "..")
                {
                    return false;
                }

                if (!string.Equals(Path.GetExtension(fileName), Extension, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                return isFile(full);
            }
            catch (ArgumentException)
            {
                return false;
            }
            catch (NotSupportedException)
            {
                return false;
            }
            catch (IOException)
            {
                return false;
            }
        }

        private static bool SameFolder(string a, string b)
        {
            StringComparison comparison = Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return string.Equals(a.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), b, comparison);
        }

        private static char[] BuildInvalidPathChars()
        {
            StringBuilder builder = new StringBuilder(InvalidNameChars.Length);

            foreach (char c in InvalidNameChars)
            {
                if (c != '/' && c != '\\')
                {
                    builder.Append(c);
                }
            }

            return builder.ToString().ToCharArray();
        }

        private static char[] BuildInvalidNameChars()
        {
            // Control characters 0 to 31, then the Windows punctuation set.
            char[] punctuation = { '"', '<', '>', '|', ':', '*', '?', '\\', '/' };
            StringBuilder builder = new StringBuilder(32 + punctuation.Length);

            for (int code = 0; code < 32; code++)
            {
                builder.Append((char)code);
            }

            builder.Append(punctuation);
            return builder.ToString().ToCharArray();
        }
    }
}

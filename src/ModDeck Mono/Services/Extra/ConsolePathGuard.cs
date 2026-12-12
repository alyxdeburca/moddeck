using System;
using ArisenStudio.Services;

namespace ArisenStudio.Services.Extra
{
    /// <summary>
    /// Pure checks on PS3 console paths, run before a file or folder is deleted on the console. The paths come partly from
    /// remote data (install templates, package names), so each one is checked here first. String work only: no FTP, no I/O.
    /// A path is accepted when it is absolute, starts with the internal drive "/dev_hdd0" or one of the USB ports in
    /// <see cref="ConsolePaths.UsbPorts" />, has no empty, "." or ".." segment, no backslash, no control character and no
    /// unresolved "{" or "}", and has at least <see cref="MinimumSegments" /> segments (the root, a folder and a name). The
    /// depth rule refuses "/dev_hdd0/game" and "/dev_hdd0/home" and anything shallower than a folder under a root.
    /// Comparison of the root names is exact (case-sensitive), as the console's own names are.
    /// </summary>
    public static class ConsolePathGuard
    {
        /// <summary>The internal drive, as its first segment in a console path (no slashes).</summary>
        public const string InternalRoot = "dev_hdd0";

        /// <summary>The fewest segments a path may have: the root, a folder and a name.</summary>
        public const int MinimumSegments = 3;

        /// <summary>
        /// Whether a file on the console may be deleted. Checked by <see cref="ProblemWith" /> with isFolder false.
        /// </summary>
        /// <param name="path"> The console path, with forward slashes. </param>
        /// <returns> True when the path is accepted. </returns>
        public static bool IsSafeConsoleFilePath(string path)
        {
            return ProblemWith(path, false) == null;
        }

        /// <summary>
        /// Whether a folder on the console may be deleted recursively. The path must not end with a separator; to check a
        /// folder written with the usual trailing slash, pass it through <see cref="WithoutTrailingSlash" /> first.
        /// </summary>
        /// <param name="path"> The console folder path, with forward slashes. </param>
        /// <returns> True when the path is accepted. </returns>
        public static bool IsSafeConsoleFolder(string path)
        {
            return ProblemWith(path, true) == null;
        }

        /// <summary>
        /// Removes one trailing forward slash, so "/dev_hdd0/game/BLUS30001/" gives "/dev_hdd0/game/BLUS30001". A path with no
        /// trailing slash, a null path and the single slash "/" are returned unchanged.
        /// </summary>
        /// <param name="path"> The console path. </param>
        /// <returns> The path without its trailing slash. </returns>
        public static string WithoutTrailingSlash(string path)
        {
            if (path != null && path.Length > 1 && path[path.Length - 1] == '/')
            {
                return path.Substring(0, path.Length - 1);
            }

            return path;
        }

        /// <summary>
        /// The reason a console path is refused, or null when it is accepted. Never throws. The reason never includes the
        /// path itself, so it can be shown next to the path in a status line.
        /// </summary>
        /// <param name="path"> The console path. </param>
        /// <param name="isFolder"> True when the path is a folder, which must not end with a separator. </param>
        /// <returns> The reason, or null. </returns>
        public static string ProblemWith(string path, bool isFolder)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return "the path is empty";
            }

            if (path[0] != '/')
            {
                return "the path is not absolute";
            }

            foreach (char c in path)
            {
                if (c < ' ')
                {
                    return "the path contains a control character";
                }

                if (c == '\\')
                {
                    return "the path contains a backslash";
                }

                if (c == '{' || c == '}')
                {
                    return "the path has a placeholder that was not filled in";
                }
            }

            if (isFolder && path.Length > 1 && path[path.Length - 1] == '/')
            {
                return "the folder path ends with a separator";
            }

            string[] segments = path.Substring(1).Split('/');

            foreach (string segment in segments)
            {
                if (segment.Length == 0)
                {
                    return "the path has an empty segment";
                }

                if (segment.Trim().Length == 0)
                {
                    return "the path has a segment with only spaces";
                }

                if (segment == "." || segment == "..")
                {
                    return "the path has a '" + segment + "' segment";
                }
            }

            if (segments.Length < MinimumSegments)
            {
                return "the path is too shallow: it needs a root, a folder and a name";
            }

            if (!IsKnownRoot(segments[0]))
            {
                return "the path is not under " + InternalRoot + " or a USB port";
            }

            return null;
        }

        /// <summary>
        /// The root-only check the install planner runs before it downloads anything (D-109). It accepts a path that is
        /// absolute and whose first segment is <see cref="InternalRoot" /> or a USB port (for example "/dev_hdd0/game/..." or
        /// "/dev_usb000/..."), and refuses "/dev_flash/...", "/dev_hdd1/...", "/dev_bdvd/..." and every other root. A template
        /// whose root is a placeholder ("/{USBDEV}/...") is accepted here, because its root is only known after the fill;
        /// <see cref="ProblemWith" /> checks it then. Never throws. The reason never includes the path.
        /// </summary>
        /// <param name="template"> The install path, as written or with its placeholders. </param>
        /// <returns> The reason, or null when the root is allowed. </returns>
        public static string RootProblemWith(string template)
        {
            if (string.IsNullOrEmpty(template))
            {
                return "the install path is empty";
            }

            if (template[0] != '/')
            {
                return "the install path is not absolute";
            }

            int end = template.IndexOf('/', 1);
            string root = end < 0 ? template.Substring(1) : template.Substring(1, end - 1);

            if (root.IndexOf('{') == 0)
            {
                return null;
            }

            if (!IsKnownRoot(root))
            {
                return "the install path is not under " + InternalRoot + " or a USB port";
            }

            return null;
        }

        private static bool IsKnownRoot(string segment)
        {
            if (string.Equals(segment, InternalRoot, StringComparison.Ordinal))
            {
                return true;
            }

            foreach (string usbPort in ConsolePaths.UsbPorts)
            {
                if (string.Equals(segment, usbPort, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }
}

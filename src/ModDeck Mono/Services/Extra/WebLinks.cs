using System;
using System.Diagnostics;
using System.IO;

namespace ArisenStudio.Services.Extra
{
    /// <summary>
    /// Checks and opens web links (absolute http or https only) and existing local folders. Text that comes from remote
    /// data (feeds, database descriptions, rich text link clicks) must pass <see cref="TryGetWebUri" /> before it is
    /// launched. Parsing never starts a process. A process starts only when <see cref="OpenWebLink" /> or
    /// <see cref="OpenFolder" /> passes a check and the start delegate is called.
    /// </summary>
    public static class WebLinks
    {
        /// <summary>Longest link text accepted. Longer text is refused before it is parsed.</summary>
        public const int MaxLinkLength = 2048;

        /// <summary>Longest folder path accepted by <see cref="OpenFolder" />.</summary>
        public const int MaxPathLength = 4096;

        private static readonly Launcher DefaultLauncher = new Launcher(null);

        /// <summary>
        /// Parses text as an absolute http or https link with a non-empty host. Returns false for every other scheme
        /// (file, ftp, mailto, javascript, data, custom schemes), UNC and relative text, control characters, backslashes,
        /// user info (for example http://a@b), and text longer than <see cref="MaxLinkLength" /> (the length is checked
        /// before the trim). Trim rule: ordinary spaces (U+0020) at either end are removed first, and the trimmed text is
        /// the one checked and returned. Other whitespace at either end (tab, no-break space and so on) is refused, not
        /// trimmed. A text of spaces only is refused. A space between characters is accepted and <see cref="System.Uri" />
        /// writes it as %20. Other whitespace is refused anywhere in the text.
        /// Never throws. On success, <paramref name="uri" /> is the parsed absolute link of the trimmed text.
        /// </summary>
        public static bool TryGetWebUri(string text, out Uri uri)
        {
            uri = null;
            if (string.IsNullOrEmpty(text) || text.Length > MaxLinkLength)
            {
                return false;
            }

            // Only ordinary spaces at the ends are trimmed. Everything after this point works on the trimmed link.
            string link = text.Trim(' ');
            if (link.Length == 0)
            {
                return false;
            }

            for (int i = 0; i < link.Length; i++)
            {
                char c = link[i];
                if (char.IsControl(c) || c == '\\' || (char.IsWhiteSpace(c) && c != ' '))
                {
                    return false;
                }
            }

            Uri parsed;
            if (!Uri.TryCreate(link, UriKind.Absolute, out parsed))
            {
                return false;
            }

            if (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps)
            {
                return false;
            }

            if (string.IsNullOrEmpty(parsed.Host) || parsed.UserInfo.Length > 0)
            {
                return false;
            }

            // Look at the raw authority too, so that a user-info part is refused even where the parser hides it.
            int schemeEnd = link.IndexOf("://", StringComparison.Ordinal);
            if (schemeEnd < 0)
            {
                return false;
            }

            int authorityStart = schemeEnd + 3;
            int authorityEnd = link.IndexOfAny(new char[] { '/', '?', '#' }, authorityStart);
            string authority = authorityEnd < 0
                ? link.Substring(authorityStart)
                : link.Substring(authorityStart, authorityEnd - authorityStart);
            if (authority.Length == 0 || authority.IndexOf('@') >= 0 || authority.IndexOf(' ') >= 0)
            {
                return false;
            }

            uri = parsed;
            return true;
        }

        /// <summary>
        /// Opens a web link in the default browser through the default launcher. Returns false when the text is refused
        /// or the start fails. Nothing is started for refused text.
        /// </summary>
        public static bool OpenWebLink(string text)
        {
            return DefaultLauncher.OpenWebLink(text);
        }

        /// <summary>
        /// Opens an existing local folder through the default launcher. Files, missing paths, relative paths and UNC
        /// paths are refused. Returns false when refused or the start fails.
        /// </summary>
        public static bool OpenFolder(string path)
        {
            return DefaultLauncher.OpenFolder(path);
        }

        /// <summary>
        /// Text of the last start failure on the default launcher, or null. Refused input does not set it.
        /// </summary>
        public static string LastError
        {
            get { return DefaultLauncher.LastError; }
        }

        /// <summary>
        /// Checks and opens links and folders through a start delegate. Tests pass a recording delegate, so no process
        /// starts. The default delegate calls Process.Start with UseShellExecute set and the target as the file name only.
        /// No command line is built from the text.
        /// </summary>
        public sealed class Launcher
        {
            private readonly Action<ProcessStartInfo> _start;

            /// <summary>
            /// Creates a launcher. A null <paramref name="start" /> uses Process.Start with UseShellExecute set to true.
            /// </summary>
            public Launcher(Action<ProcessStartInfo> start)
            {
                _start = start ?? DefaultStart;
            }

            /// <summary>
            /// Text of the last start failure, or null when the last start worked or nothing was started.
            /// </summary>
            public string LastError { get; private set; }

            /// <summary>
            /// Checks the text with <see cref="WebLinks.TryGetWebUri" /> and starts the absolute link once. Returns false
            /// when the text is refused, and then the start delegate is not called.
            /// </summary>
            public bool OpenWebLink(string text)
            {
                Uri uri;
                if (!TryGetWebUri(text, out uri))
                {
                    return false;
                }

                return Start(uri.AbsoluteUri);
            }

            /// <summary>
            /// Starts an existing local directory. Returns false, and does not call the start delegate, when the path is
            /// empty, relative, a UNC path, a file, or missing.
            /// </summary>
            public bool OpenFolder(string path)
            {
                if (!IsExistingLocalFolder(path))
                {
                    return false;
                }

                return Start(path);
            }

            private bool Start(string target)
            {
                LastError = null;
                try
                {
                    _start(new ProcessStartInfo(target) { UseShellExecute = true });
                    return true;
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                    return false;
                }
            }

            private static bool IsExistingLocalFolder(string path)
            {
                if (string.IsNullOrEmpty(path) || path.Length > MaxPathLength)
                {
                    return false;
                }

                for (int i = 0; i < path.Length; i++)
                {
                    if (char.IsControl(path[i]))
                    {
                        return false;
                    }
                }

                // UNC and device paths start with two separators.
                if (path.StartsWith("\\\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal))
                {
                    return false;
                }

                if (!Path.IsPathRooted(path))
                {
                    return false;
                }

                // A rooted path with a drive letter but no separator (for example C:folder) is relative to that drive.
                string root = Path.GetPathRoot(path);
                if (string.IsNullOrEmpty(root) || (root[root.Length - 1] != '\\' && root[root.Length - 1] != '/'))
                {
                    return false;
                }

                try
                {
                    return Directory.Exists(path) && !File.Exists(path);
                }
                catch (Exception)
                {
                    return false;
                }
            }

            private static void DefaultStart(ProcessStartInfo info)
            {
                Process started = Process.Start(info);
                if (started != null)
                {
                    started.Dispose();
                }
            }
        }
    }
}

using System;
using System.Collections.Generic;

namespace ArisenStudio.Services
{
    /// <summary>
    /// Pure builders for the webMAN mount requests of the three game kinds: BD, ISO and PSN. The old app sent
    /// "mount_ps3/" followed by the console path of the game picked from the list (old WebManExtensions.cs:218-221,
    /// called from old MainWindow.cs:927, :956 and :985). This class keeps that request shape, but it:
    /// takes the host from the profile address only; accepts only a path inside the game library of the kind
    /// (ConsolePaths.Library, internal drive or a USB port); names exactly one game (one path segment, not "." or "..");
    /// refuses control characters and backslashes; and percent-encodes every segment of the path.
    /// No I/O, no UI, no network. Nothing here sends a request.
    /// Unverified: needs hardware. Whether webMAN accepts the double slash the old app sent ("mount_ps3//dev_hdd0/..."),
    /// and whether it mounts the game, are not checked here.
    /// </summary>
    public static class WebManMountUrls
    {
        /// <summary>The three mount kinds. Each has its own library folders.</summary>
        public enum GameKind
        {
            /// <summary>Blu-ray folders: GAMES and GAMEZ (old FtpExtensions.cs:474, GetGamesBdAsync).</summary>
            Bd,

            /// <summary>ISO files: PS3ISO (old FtpExtensions.cs:504, GetGamesIsoAsync).</summary>
            Iso,

            /// <summary>PSN folders: GAMEI (old FtpExtensions.cs:533, GetGamesPsnAsync).</summary>
            Psn
        }

        /// <summary>
        /// Builds the host and the webMAN command for one mount. Returns false, with the reason, when the profile address or
        /// the console path is refused. Nothing is sent.
        /// </summary>
        /// <param name="kind">BD, ISO or PSN.</param>
        /// <param name="profileAddress">The profile address exactly as stored: a host name or IPv4 address, optionally with ":port".</param>
        /// <param name="consolePath">The game path as listed over FTP, for example "/dev_hdd0/GAMES/Name".</param>
        /// <param name="host">The host to send to, when the result is true. Equal to <paramref name="profileAddress" />.</param>
        /// <param name="command">The command, for example "mount_ps3//dev_hdd0/GAMES/Name", when the result is true.</param>
        /// <param name="reason">Why the request was refused, when the result is false.</param>
        public static bool TryBuildMount(GameKind kind, string profileAddress, string consolePath, out string host, out string command, out string reason)
        {
            host = null;
            command = null;

            if (!TryBuildHost(profileAddress, out reason))
            {
                return false;
            }

            if (!TryBuildCommand(kind, consolePath, out command, out reason))
            {
                command = null;
                return false;
            }

            host = profileAddress;
            return true;
        }

        /// <summary>
        /// Checks a profile address: a host name or IPv4 address (letters, digits, '.', '-'), optionally followed by one ':'
        /// and a port from 1 to 65535. Anything else is refused: a scheme, a path, a query, a user part, spaces, control
        /// characters and IPv6 literals.
        /// </summary>
        public static bool TryBuildHost(string profileAddress, out string reason)
        {
            reason = null;

            if (string.IsNullOrEmpty(profileAddress))
            {
                reason = "No console address is set.";
                return false;
            }

            int colon = profileAddress.IndexOf(':');
            string hostPart = colon < 0 ? profileAddress : profileAddress.Substring(0, colon);

            if (hostPart.Length == 0 || !IsHostCharacters(hostPart))
            {
                reason = "The console address is not a host name or an IP address.";
                return false;
            }

            if (colon >= 0 && !IsPort(profileAddress.Substring(colon + 1)))
            {
                reason = "The console address has a port that is not a number from 1 to 65535.";
                return false;
            }

            return true;
        }

        /// <summary>
        /// Builds the webMAN command for one game path. The path must start with "/", lie inside a library folder of the
        /// kind, and name exactly one game. Every segment is percent-encoded, and the leading slash is kept, so the result
        /// has the old app's shape: "mount_ps3/" followed by the encoded path.
        /// </summary>
        public static bool TryBuildCommand(GameKind kind, string consolePath, out string command, out string reason)
        {
            command = null;
            reason = null;

            if (string.IsNullOrEmpty(consolePath))
            {
                reason = "No game path was given.";
                return false;
            }

            if (consolePath[0] != '/')
            {
                reason = "The game path must start with a slash.";
                return false;
            }

            if (HasControlCharacter(consolePath) || consolePath.IndexOf('\\') >= 0)
            {
                reason = "The game path has a control character or a backslash.";
                return false;
            }

            string name = NameInLibrary(kind, consolePath);
            if (name == null)
            {
                reason = "The game path is not in the game library for this kind.";
                return false;
            }

            if (name.Length == 0 || name == "." || name == ".." || name.IndexOf('/') >= 0)
            {
                reason = "The game path must name exactly one game.";
                return false;
            }

            command = "mount_ps3/" + EncodePath(consolePath);
            return true;
        }

        // Returns the part after the library folder when the path is inside one, or null. Library roots are the internal
        // drive and each USB port (ConsolePaths.DeviceRoots), as the old FtpExtensions did.
        private static string NameInLibrary(GameKind kind, string consolePath)
        {
            string[] folders = FoldersFor(kind);

            foreach (string root in ConsolePaths.DeviceRoots(true))
            {
                foreach (string folder in folders)
                {
                    string library = ConsolePaths.Library(root, folder);
                    if (consolePath.StartsWith(library, StringComparison.Ordinal))
                    {
                        return consolePath.Substring(library.Length);
                    }
                }
            }

            return null;
        }

        private static string[] FoldersFor(GameKind kind)
        {
            switch (kind)
            {
                case GameKind.Bd:
                    return new string[] { ConsolePaths.GamesBd, ConsolePaths.GamesBdAlt };
                case GameKind.Iso:
                    return new string[] { ConsolePaths.GamesIso };
                case GameKind.Psn:
                    return new string[] { ConsolePaths.GamesPsn };
                default:
                    return new string[0];
            }
        }

        // Encodes each segment of the path and keeps the separators. The leading slash gives an empty first segment, so
        // "/dev_hdd0/GAMES/a b" becomes "/dev_hdd0/GAMES/a%20b".
        private static string EncodePath(string consolePath)
        {
            string[] segments = consolePath.Split('/');
            for (int i = 0; i < segments.Length; i++)
            {
                segments[i] = Uri.EscapeDataString(segments[i]);
            }

            return string.Join("/", segments);
        }

        private static bool HasControlCharacter(string text)
        {
            foreach (char c in text)
            {
                if (c < ' ' || c == '\u007F')
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsHostCharacters(string text)
        {
            foreach (char c in text)
            {
                bool allowed = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.' || c == '-';
                if (!allowed)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsPort(string text)
        {
            if (text.Length == 0 || text.Length > 5)
            {
                return false;
            }

            int value = 0;
            foreach (char c in text)
            {
                if (c < '0' || c > '9')
                {
                    return false;
                }

                value = value * 10 + (c - '0');
            }

            return value >= 1 && value <= 65535;
        }
    }
}

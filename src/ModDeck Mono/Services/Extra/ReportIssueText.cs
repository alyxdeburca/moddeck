using System;
using System.Text;
using System.Text.RegularExpressions;
using ArisenStudio.Extensions;

namespace ArisenStudio.Services.Extra
{
    /// <summary>
    /// Builds the text and the prefilled link for the Report Issue form. Pure: it reads no console, file or network
    /// and never starts a process. The report carries only the app version, the platform, the operating system, the
    /// runtime, the exception type name and what the user typed. It never carries an exception message, a stack
    /// trace, a console address, a console profile or game name, a user name, or a path from a home folder.
    /// Text the app fills in is scrubbed for IPv4 addresses, home-folder paths and control characters. Text the user
    /// typed is kept as typed, control characters aside. The link is checked with <see cref="WebLinks.TryGetWebUri" />,
    /// must be https, is URL-encoded, and is at most <see cref="WebLinks.MaxLinkLength" /> characters long.
    /// </summary>
    public static class ReportIssueText
    {
        /// <summary>Longest title used in the link, before encoding.</summary>
        public const int MaxTitleLength = 120;

        /// <summary>Longest report body used in the link, before encoding. Longer bodies are cut.</summary>
        public const int MaxBodyLength = 1500;

        /// <summary>Text added to the end of a body that was cut to fit the link.</summary>
        public const string TruncatedMarker = " [cut to fit the link]";

        /// <summary>Text put in place of a removed address or home-folder name.</summary>
        public const string RemovedMarker = "[removed]";

        private static readonly Regex Ipv4Address = new Regex(@"\b(?:\d{1,3}\.){3}\d{1,3}\b", RegexOptions.CultureInvariant);

        private static readonly Regex HomeFolderPath = new Regex(
            @"(?i)(/home/[^/\s]+|/Users/[^/\s]+|/root(?=/|\s|$)|[A-Za-z]:\\Users\\[^\\\s]+)",
            RegexOptions.CultureInvariant);

        // \A and \z, not ^ and $: in .NET, $ also matches before a final newline, which would let "1.2\n" into the body.
        private static readonly Regex VersionText = new Regex(@"\A[A-Za-z0-9 .+_\-]{1,40}\z", RegexOptions.CultureInvariant);

        /// <summary>
        /// Facts the report states about the app and the machine. Every field is plain text. Nothing here is a secret.
        /// </summary>
        public sealed class ReportFacts
        {
            /// <summary>App version name, for example "Beta v1.2.3.4".</summary>
            public string AppVersion { get; set; }

            /// <summary>Platform name from Environment.OSVersion.Platform, for example "Unix" or "Win32NT".</summary>
            public string Platform { get; set; }

            /// <summary>Operating system version text from Environment.OSVersion.VersionString.</summary>
            public string OperatingSystem { get; set; }

            /// <summary>Runtime version text, for example "4.0.30319.42000".</summary>
            public string Runtime { get; set; }

            /// <summary>True when the process is 64-bit.</summary>
            public bool Is64BitProcess { get; set; }
        }

        /// <summary>
        /// Reads the facts for this running app. Reads the version name, the OS version text and the runtime version.
        /// Does not read the machine name, the user name, the home folder, the network or any console profile.
        /// </summary>
        public static ReportFacts CurrentFacts()
        {
            return new ReportFacts
            {
                AppVersion = UpdateExtensions.CurrentVersionName,
                Platform = Environment.OSVersion.Platform.ToString(),
                OperatingSystem = Environment.OSVersion.VersionString,
                Runtime = Environment.Version.ToString(),
                Is64BitProcess = Environment.Is64BitProcess
            };
        }

        /// <summary>
        /// Builds the plain-text report body. Lines are: app version, platform, operating system, runtime, process
        /// bitness, the exception type name when there is one, and the user's own text when there is some.
        /// No exception message and no stack trace is ever part of the body.
        /// </summary>
        /// <param name="facts">The facts to state. A null value states nothing but the labels.</param>
        /// <param name="exceptionTypeName">Full type name of the exception, or null or empty for none.</param>
        /// <param name="userText">Text the user typed, or null or empty. It is kept as typed, apart from control characters.</param>
        /// <returns>The body text. Never null.</returns>
        public static string BuildBody(ReportFacts facts, string exceptionTypeName, string userText)
        {
            ReportFacts f = facts ?? new ReportFacts();
            StringBuilder body = new StringBuilder();

            body.Append("App version: ").Append(CleanVersion(f.AppVersion)).Append('\n');
            body.Append("Platform: ").Append(Scrub(f.Platform)).Append('\n');
            body.Append("Operating system: ").Append(Scrub(f.OperatingSystem)).Append('\n');
            body.Append("Runtime: ").Append(Scrub(f.Runtime)).Append('\n');
            body.Append("Process: ").Append(f.Is64BitProcess ? "64-bit" : "32-bit").Append('\n');

            string type = Scrub(exceptionTypeName);
            if (type.Length > 0)
            {
                body.Append("Exception type: ").Append(type).Append('\n');
            }

            string typed = KeepTypedText(userText);
            if (typed.Length > 0)
            {
                body.Append('\n').Append("Description from the user:").Append('\n').Append(typed);
            }

            return body.ToString();
        }

        /// <summary>
        /// Title for the link. "Exception: " and the type name when there is a type, otherwise "Issue report".
        /// The message is never used.
        /// </summary>
        /// <param name="exceptionTypeName">Full type name of the exception, or null or empty.</param>
        /// <returns>The title text. Never null.</returns>
        public static string TitleFor(string exceptionTypeName)
        {
            string type = Scrub(exceptionTypeName);
            return type.Length == 0 ? "Issue report" : "Exception: " + type;
        }

        /// <summary>
        /// Builds the prefilled report link for an exception: the title and body come from <see cref="TitleFor" /> and
        /// <see cref="BuildBody" /> with <see cref="CurrentFacts" />. The exception message and stack trace are not used.
        /// Returns false, and leaves <paramref name="url" /> null, when no valid link can be built.
        /// </summary>
        /// <param name="formAddress">The https address of the report form, without a query.</param>
        /// <param name="exception">The exception. May be null.</param>
        /// <param name="url">The prefilled link when the method returns true.</param>
        /// <returns>True when the link passed the checks.</returns>
        public static bool TryBuildExceptionUrl(string formAddress, Exception exception, out string url)
        {
            string type = exception == null ? null : exception.GetType().FullName;
            string body = BuildBody(CurrentFacts(), type, null);
            return TryBuildIssueUrl(formAddress, TitleFor(type), body, out url);
        }

        /// <summary>
        /// Builds the prefilled link: formAddress?title=...&amp;description=..., both values URL-encoded. The title is
        /// cut to <see cref="MaxTitleLength" /> and the body to <see cref="MaxBodyLength" />. A body that still does not
        /// fit in <see cref="WebLinks.MaxLinkLength" /> characters is cut again, at a character boundary, and
        /// <see cref="TruncatedMarker" /> is added. The result must pass <see cref="WebLinks.TryGetWebUri" /> and must be
        /// https. Never throws. Returns false, and leaves <paramref name="url" /> null, when any check fails.
        /// </summary>
        /// <param name="formAddress">The https address of the report form, without a query.</param>
        /// <param name="title">Title text. Scrubbed before it is used.</param>
        /// <param name="body">Body text, as built by <see cref="BuildBody" />.</param>
        /// <param name="url">The link when the method returns true.</param>
        /// <returns>True when a valid link was built.</returns>
        public static bool TryBuildIssueUrl(string formAddress, string title, string body, out string url)
        {
            url = null;
            try
            {
                Uri formUri;
                if (string.IsNullOrEmpty(formAddress)
                    || !Uri.TryCreate(formAddress, UriKind.Absolute, out formUri)
                    || formUri.Scheme != Uri.UriSchemeHttps)
                {
                    return false;
                }

                string head = formAddress + "?title="
                    + Uri.EscapeDataString(CutAtBoundary(Scrub(title), MaxTitleLength))
                    + "&description=";
                if (head.Length >= WebLinks.MaxLinkLength)
                {
                    return false;
                }

                string text = CutAtBoundary(body ?? string.Empty, MaxBodyLength);
                if (head.Length + Uri.EscapeDataString(text).Length > WebLinks.MaxLinkLength)
                {
                    while (text.Length > 0
                        && head.Length + Uri.EscapeDataString(text + TruncatedMarker).Length > WebLinks.MaxLinkLength)
                    {
                        text = CutAtBoundary(text, text.Length - 1);
                    }

                    text = text + TruncatedMarker;
                }

                string candidate = head + Uri.EscapeDataString(text);
                Uri parsed;
                if (candidate.Length > WebLinks.MaxLinkLength
                    || !WebLinks.TryGetWebUri(candidate, out parsed)
                    || parsed.Scheme != Uri.UriSchemeHttps)
                {
                    return false;
                }

                url = candidate;
                return true;
            }
            catch (ArgumentException)
            {
                // Uri.EscapeDataString refuses an unpaired surrogate. No link is built from such text.
                url = null;
                return false;
            }
        }

        /// <summary>
        /// Shows the app version in the form the old app used. Only letters, digits, spaces and . + _ - pass. Anything
        /// else is replaced by "unknown", so the version can never carry an address or a path.
        /// </summary>
        private static string CleanVersion(string version)
        {
            if (string.IsNullOrEmpty(version) || !VersionText.IsMatch(version))
            {
                return "unknown";
            }

            return version;
        }

        /// <summary>
        /// Removes control characters (they become spaces), removes IPv4 addresses and home-folder paths, and trims.
        /// Used on every fact the app fills in.
        /// </summary>
        private static string Scrub(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            StringBuilder clean = new StringBuilder(text.Length);
            foreach (char c in text)
            {
                clean.Append(char.IsControl(c) ? ' ' : c);
            }

            string scrubbed = HomeFolderPath.Replace(clean.ToString(), RemovedMarker);
            scrubbed = Ipv4Address.Replace(scrubbed, RemovedMarker);
            return scrubbed.Trim();
        }

        /// <summary>
        /// Keeps the user's line breaks and drops other control characters (they become spaces). Trims the ends.
        /// The text is not scrubbed: the user typed it, so it is theirs to send.
        /// </summary>
        private static string KeepTypedText(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            StringBuilder clean = new StringBuilder(text.Length);
            foreach (char c in text)
            {
                if (c == '\r')
                {
                    continue;
                }

                clean.Append(c == '\n' || !char.IsControl(c) ? c : ' ');
            }

            return CutAtBoundary(clean.ToString().Trim(), MaxBodyLength);
        }

        /// <summary>
        /// Returns the first <paramref name="length" /> characters, or the whole text when it is shorter. Does not leave
        /// a high surrogate at the end, so a character pair is never split.
        /// </summary>
        private static string CutAtBoundary(string text, int length)
        {
            if (text == null)
            {
                return string.Empty;
            }

            if (length <= 0)
            {
                return string.Empty;
            }

            if (text.Length <= length)
            {
                return text;
            }

            int end = length;
            if (char.IsHighSurrogate(text[end - 1]))
            {
                end--;
            }

            return text.Substring(0, end);
        }
    }
}

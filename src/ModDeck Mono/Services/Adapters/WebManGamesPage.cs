using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ArisenStudio.Services.Adapters
{
    /// <summary>
    /// One game of the webMAN games listing (games.ps3). <see cref="Url"/> is the absolute mount address on the console
    /// (the address the old embedded page navigated to when a game link was clicked); <see cref="Title"/> is the text of the link.
    /// </summary>
    public sealed class WebManGameEntry
    {
        public string Title { get; set; }

        public string Url { get; set; }

        /// <summary>The image address of the game, when the listing has one; otherwise null. Not fetched.</summary>
        public string IconUrl { get; set; }
    }

    /// <summary>
    /// Reads the webMAN games listing. The old launcher showed the page in a WebView2 control and hid its search box and
    /// menu (ids "search", "iwrap", "menu-icon", GameLauncher.cs:48-50). The port reads the same page: every link whose
    /// address is a mount command (<c>mount.ps3</c> or <c>mount_ps3</c>) is a game. The parser is tolerant: broken markup
    /// is read as far as it goes, and a page with no game links gives an empty list. It never throws and does no I/O.
    /// UNVERIFIED: needs a PS3 running webMAN (the exact page markup is not in the old code). See the morning checklist.
    /// </summary>
    public static class WebManGamesPage
    {
        private static readonly Regex AnchorPattern = new Regex(@"<a\b([^>]*)>(.*?)</a\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        private static readonly Regex HrefPattern = new Regex(@"\bhref\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))", RegexOptions.IgnoreCase);
        private static readonly Regex TitleAttributePattern = new Regex(@"\btitle\s*=\s*(?:""([^""]*)""|'([^']*)')", RegexOptions.IgnoreCase);
        private static readonly Regex ImageSourcePattern = new Regex(@"<img\b[^>]*\bsrc\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        private static readonly Regex TagPattern = new Regex(@"<[^>]*>", RegexOptions.Singleline);
        private static readonly Regex SpacePattern = new Regex(@"\s+");

        /// <summary>
        /// The games in the listing, in page order, without duplicate mount addresses. <paramref name="consoleAddress"/> is the
        /// console's address (host or host:port); relative links are resolved against it, and an absolute link to another host
        /// is refused (it is left out).
        /// </summary>
        public static List<WebManGameEntry> Parse(string html, string consoleAddress)
        {
            List<WebManGameEntry> games = new List<WebManGameEntry>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (string.IsNullOrEmpty(html) || string.IsNullOrEmpty(consoleAddress))
            {
                return games;
            }

            foreach (Match anchor in AnchorPattern.Matches(html))
            {
                string attributes = anchor.Groups[1].Value;
                string inner = anchor.Groups[2].Value;

                string href = FirstGroup(HrefPattern.Match(attributes));
                string url;

                if (href == null || !TryResolveMountUrl(consoleAddress, WebUtility.HtmlDecode(href.Trim()), out url))
                {
                    continue;
                }

                if (!seen.Add(url))
                {
                    continue;
                }

                string title = CleanText(inner);

                if (string.IsNullOrEmpty(title))
                {
                    Match titleAttribute = TitleAttributePattern.Match(attributes);
                    title = titleAttribute.Success ? CleanText(FirstGroup(titleAttribute)) : null;
                }

                if (string.IsNullOrEmpty(title))
                {
                    title = LastSegment(url);
                }

                string icon = null;
                Match image = ImageSourcePattern.Match(inner);
                if (image.Success)
                {
                    string source = FirstGroup(image);
                    icon = source == null ? null : WebUtility.HtmlDecode(source.Trim());
                }

                games.Add(new WebManGameEntry { Title = title, Url = url, IconUrl = icon });
            }

            return games;
        }

        /// <summary>
        /// Builds the absolute mount address from a link. Relative links (the usual webMAN form) are resolved against the console
        /// address. Refused (returns false): an empty link, a link with a ".." segment, a link that is not a mount command, and an
        /// absolute link whose host is not the console.
        /// </summary>
        public static bool TryResolveMountUrl(string consoleAddress, string href, out string url)
        {
            url = null;

            if (string.IsNullOrEmpty(consoleAddress) || string.IsNullOrWhiteSpace(href))
            {
                return false;
            }

            string candidate = href.Trim();

            if (candidate.IndexOf("..", StringComparison.Ordinal) >= 0 || candidate.IndexOfAny(new[] { '\r', '\n', '"', '\'', '<', '>' }) >= 0)
            {
                return false;
            }

            string host = HostOf(consoleAddress);

            if (candidate.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || candidate.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                Uri absolute;
                if (!Uri.TryCreate(candidate, UriKind.Absolute, out absolute) || !string.Equals(absolute.Host, host, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                candidate = absolute.PathAndQuery.TrimStart('/');
            }

            candidate = candidate.TrimStart('/');

            if (!IsMountCommand(candidate))
            {
                return false;
            }

            url = "http://" + consoleAddress.Trim().TrimEnd('/') + "/" + candidate;
            return true;
        }

        /// <summary>The webMAN games listing address for a console (games.ps3 with the old "?" suffix).</summary>
        public static string GamesListUrl(string consoleAddress)
        {
            return "http://" + consoleAddress.Trim().TrimEnd('/') + "/games.ps3?";
        }

        /// <summary>The webMAN address that starts the mounted game (the old page navigated to play.ps3 after mount.ps3).</summary>
        public static string PlayUrl(string consoleAddress)
        {
            return "http://" + consoleAddress.Trim().TrimEnd('/') + "/play.ps3?";
        }

        private static bool IsMountCommand(string path)
        {
            string lower = path.ToLowerInvariant();
            return lower.StartsWith("mount.ps3", StringComparison.Ordinal) || lower.StartsWith("mount_ps3", StringComparison.Ordinal);
        }

        private static string HostOf(string consoleAddress)
        {
            string value = consoleAddress.Trim().TrimEnd('/');
            int slash = value.IndexOf('/');
            if (slash >= 0)
            {
                value = value.Substring(0, slash);
            }

            int colon = value.LastIndexOf(':');
            if (colon > 0 && value.IndexOf(':') == colon)
            {
                value = value.Substring(0, colon);
            }

            return value;
        }

        private static string LastSegment(string url)
        {
            string path = url;
            int slash = path.LastIndexOf('/');
            if (slash >= 0 && slash < path.Length - 1)
            {
                path = path.Substring(slash + 1);
            }

            try
            {
                return Uri.UnescapeDataString(path);
            }
            catch (FormatException)
            {
                return path;
            }
        }

        private static string CleanText(string markup)
        {
            if (string.IsNullOrEmpty(markup))
            {
                return null;
            }

            string text = WebUtility.HtmlDecode(TagPattern.Replace(markup, " "));
            text = SpacePattern.Replace(text, " ").Trim();
            return text.Length == 0 ? null : text;
        }

        private static string FirstGroup(Match match)
        {
            if (!match.Success)
            {
                return null;
            }

            for (int i = 1; i < match.Groups.Count; i++)
            {
                if (match.Groups[i].Success)
                {
                    return match.Groups[i].Value;
                }
            }

            return null;
        }
    }

    /// <summary>
    /// The HTTP calls of the PS3 Game Launcher: the games listing, a mount address and the play address. Each call has a
    /// timeout and a cancellation token, and runs asynchronously (never on the UI thread). Nothing is sent in smoke mode:
    /// the caller checks the smoke flag first.
    /// UNVERIFIED: needs a PS3 running webMAN.
    /// </summary>
    public static class WebManGamesClient
    {
        private static readonly HttpClient Client = CreateClient();

        // One client for the webMAN calls, built with the port's strict handler (TLS 1.2/1.3 and the strict callback). The console
        // is reached over plain http, so no certificate is checked here; the handler is still the port's single policy.
        // Mono ignores ServicePointManager callbacks, so the policy lives on the handler, not on ServicePointManager.
        private static HttpClient CreateClient()
        {
            return ArisenStudio.Extensions.HttpExtensions.CreateStrictHttpClient(TimeSpan.FromSeconds(15));
        }

        /// <summary>Downloads a page as text. Throws when the console does not answer or answers with an error.</summary>
        public static async Task<string> GetTextAsync(string url, CancellationToken token)
        {
            using (HttpResponseMessage response = await Client.GetAsync(url, token))
            {
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync();
            }
        }

        /// <summary>Sends a webMAN command (a mount or play address) and discards the answer.</summary>
        public static async Task SendAsync(string url, CancellationToken token)
        {
            using (HttpResponseMessage response = await Client.GetAsync(url, token))
            {
                response.EnsureSuccessStatusCode();
            }
        }
    }
}

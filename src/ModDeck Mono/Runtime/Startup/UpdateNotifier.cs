using System;
using System.Threading;
using System.Threading.Tasks;
using ArisenStudio.Constants;

namespace ArisenStudio.Runtime.Startup
{
    /// <summary>
    /// Outcome of one update check. <see cref="NoticeNeeded" /> is true only when the feed version is newer than the
    /// running version. <see cref="Error" /> is set when the check could not be completed; it is for the log, not a dialog.
    /// </summary>
    public sealed class UpdateCheckOutcome
    {
        public bool NoticeNeeded { get; set; }

        public string LatestVersion { get; set; }

        /// <summary>Null when the check completed (whether or not an update exists).</summary>
        public string Error { get; set; }
    }

    /// <summary>
    /// Notify-only update check. It downloads and parses the update feed and compares the version. It never downloads an
    /// installer, never starts a process and never runs elevated. Showing the notice is the caller's job
    /// (AppHost.UpdateAvailable, which the ribbon button already listens to). Clicking the notice opens
    /// <see cref="ReleasesPage" /> through the web-link helper, not the feed url.
    /// Old source: Extensions/UpdateExtensions.cs:68-99 (check at start, result handling), MainWindow.cs:224 (called after
    /// the internet check). Caller must run this only in normal mode, after the internet check, from the shell's Shown
    /// handler. Never call it from smoke mode.
    /// </summary>
    public static class UpdateNotifier
    {
        /// <summary>Whole-request timeout, from the start of the request to the end of the body.</summary>
        public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

        /// <summary>
        /// Page opened when the user chooses to view the latest ModDeck release in a browser.
        /// </summary>
        public const string ReleasesPage = Urls.ModDeckReleasesPage;

        /// <summary>
        /// User-Agent for the update check request.
        /// </summary>
        public const string UserAgent = ModDeckUpdater.UserAgent;

        /// <summary>
        /// Checks ModDeck's GitHub Releases API (https only, 10 second timeout, size cap) and compares with
        /// <paramref name="runningVersion" />. Never throws.
        /// </summary>
        /// <param name="runningVersion">Running assembly version text, for example "0.1.0.0".</param>
        /// <param name="cancellationToken">Cancels the request. A cancelled check returns an outcome with Error set.</param>
        public static async Task<UpdateCheckOutcome> CheckAsync(string runningVersion, CancellationToken cancellationToken)
        {
            ModDeckUpdateCheckResult check = await ModDeckUpdater.CheckForUpdateAsync(runningVersion, cancellationToken).ConfigureAwait(false);
            return new UpdateCheckOutcome
            {
                NoticeNeeded = check.UpdateAvailable,
                LatestVersion = check.Release != null ? check.Release.Version : null,
                Error = check.Error
            };
        }
    }
}

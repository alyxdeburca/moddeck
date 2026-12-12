using ArisenStudio.Constants;
using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace ArisenStudio.Runtime.Startup
{
    /// <summary>
    /// Result of the startup server status check (D-63). Only <see cref="Maintenance"/> is an explicit maintenance signal
    /// (a readable status body that is not "OK"). <see cref="Unreachable"/> (network failure, timeout, HTTP error) means
    /// offline (D-62): the caller keeps the app open and never treats it as maintenance.
    /// </summary>
    public enum ServerStatus
    {
        Up,
        Maintenance,
        Unreachable
    }

    /// <summary>
    /// Asks the server status URL whether the database server is up.
    /// Ported from MainWindow.CheckDatabaseStatus (old source: Forms/Windows/MainWindow.cs:339-366).
    /// No UI and no settings access.
    /// </summary>
    public static class StartupStatusCheck
    {
        /// <summary>
        /// User-Agent sent with the status request (same string as the old app).
        /// </summary>
        public const string UserAgent = "ArisenStudio-CheckDatabaseStatus";

        /// <summary>
        /// Default request timeout (Q-011). 15 s, so an unreachable server does not stall Linux startup for the 100 s the old default allowed.
        /// </summary>
        public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(15);

        /// <summary>
        /// Returns <see cref="ServerStatus.Up"/> when the body equals "OK" (ignoring case, no trimming), <see cref="ServerStatus.Maintenance"/>
        /// when a successful response has any other body (the old "Database status not OK" rule, MainWindow.cs:353-357), and
        /// <see cref="ServerStatus.Unreachable"/> for a non-success HTTP status, a timeout, a cancelled token or any other exception.
        /// </summary>
        /// <param name="timeout">Request timeout. Null uses <see cref="DefaultTimeout"/>.</param>
        /// <param name="cancellationToken">Cancels the request. A cancelled request is Unreachable.</param>
        /// <param name="logError">Optional sink for the status messages. May be null.</param>
        public static Task<ServerStatus> GetStatusAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default(CancellationToken), Action<string> logError = null)
        {
            return GetStatusAsync(Urls.StatusCheck, timeout, cancellationToken, logError);
        }

        internal static async Task<ServerStatus> GetStatusAsync(string statusUrl, TimeSpan? timeout = null, CancellationToken cancellationToken = default(CancellationToken), Action<string> logError = null)
        {
            if (string.IsNullOrEmpty(statusUrl))
            {
                return ServerStatus.Unreachable;
            }

            using (HttpClient client = ArisenStudio.Extensions.HttpExtensions.CreateStrictHttpClient(timeout ?? DefaultTimeout))
            {
                try
                {
                    client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);

                    using (HttpResponseMessage response = await client.GetAsync(statusUrl, cancellationToken).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode)
                        {
                            // No readable status text: this is not an explicit maintenance signal (D-63).
                            logError?.Invoke("Database status request failed: HTTP " + (int)response.StatusCode + ".");
                            return ServerStatus.Unreachable;
                        }

                        string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

                        if (string.Equals(body, "OK", StringComparison.OrdinalIgnoreCase))
                        {
                            return ServerStatus.Up;
                        }

                        logError?.Invoke("Database status not OK.");
                        return ServerStatus.Maintenance;
                    }
                }
                catch (Exception ex)
                {
                    logError?.Invoke("Unable to load database status: " + ex.Message);
                    return ServerStatus.Unreachable;
                }
            }
        }
    }
}

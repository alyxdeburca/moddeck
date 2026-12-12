using System;
using System.Net;
using System.Threading.Tasks;
using ArisenStudio.Models.Resources;
using ArisenStudio.Runtime;

namespace ArisenStudio.Services.Adapters
{
    /// <summary>
    /// Read-only webMAN presence check, and the popup gate the PS3 transfer operations use.
    /// The old check, <c>WebManExtensions.IsWebManInstalled</c> (old <c>Extensions/PS3/WebManExtensions.cs:20-33</c>, called
    /// from old <c>MainWindow.cs:1160</c>), writes the console LED. Its helper swallows every error, so the call returns
    /// true whenever the write did not throw, which is always. This class does not use it (deviation, see the report).
    /// Unverified: needs hardware (a PS3 with webMAN on the network).
    /// </summary>
    internal static class Ps3WebManPresence
    {
        // webMAN's game-info path: the one WebManExtensions.GetGameAsync reads (WebManExtensions.cs:83). A read only.
        private const string ProbePath = "/cpursx.ps3?/sman.ps3";

        /// <summary>
        /// Asks webMAN whether it is installed with one read-only GET. True only for an HTTP 200 answer. A refused
        /// connection, a timeout, a redirect or any other status is false. Never throws. No proxy, no redirects.
        /// Waits for the network (up to <paramref name="timeoutMilliseconds" />), so do not call it on the UI thread.
        /// </summary>
        /// <param name="address">Console address, host or host:port. Null or empty is false.</param>
        /// <param name="timeoutMilliseconds">Connect and read timeout.</param>
        public static async Task<bool> ProbeAsync(string address, int timeoutMilliseconds)
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                return false;
            }

            try
            {
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create("http://" + address + ProbePath);
                request.Method = "GET";
                request.Timeout = timeoutMilliseconds;
                request.ReadWriteTimeout = timeoutMilliseconds;
                request.AllowAutoRedirect = false;
                request.KeepAlive = false;
                request.Proxy = null;

                // GetResponseAsync throws a WebException for any non-2xx status, so only a 200 gets here.
                using (HttpWebResponse response = (HttpWebResponse)await request.GetResponseAsync().ConfigureAwait(false))
                {
                    return response.StatusCode == HttpStatusCode.OK;
                }
            }
            catch (WebException)
            {
                // Refused, timed out, or answered with a non-2xx status: not installed.
                return false;
            }
            catch (Exception ex)
            {
                AppHost.Logger?.Invoke(ex, "webMAN check failed. Error: " + ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Builds the <see cref="Ps3TransferHooks.IsWebManInstalled" /> delegate. It is true only when the profile is a PS3
        /// and is the connected console, and the connection recorded that webMAN answered. It reads two cached values and
        /// does no I/O, so it is safe on any thread. Any other profile, or no connection, gets false.
        /// </summary>
        /// <param name="connectedProfile">The connected profile, or null when not connected.</param>
        /// <param name="webManInstalled">The webMAN flag the connection recorded at connect.</param>
        public static Func<ConsoleProfile, bool> CreatePopupGate(Func<ConsoleProfile> connectedProfile, Func<bool> webManInstalled)
        {
            if (connectedProfile == null)
            {
                throw new ArgumentNullException("connectedProfile");
            }

            if (webManInstalled == null)
            {
                throw new ArgumentNullException("webManInstalled");
            }

            return delegate (ConsoleProfile profile)
            {
                if (profile == null || profile.Platform != ArisenStudio.Platform.PS3)
                {
                    return false;
                }

                if (!SameConsole(profile, connectedProfile()))
                {
                    return false;
                }

                return webManInstalled();
            };
        }

        /// <summary>
        /// True when both profiles name the same console address (trimmed, case-insensitive). A null profile or an empty
        /// address is never the same console.
        /// </summary>
        internal static bool SameConsole(ConsoleProfile a, ConsoleProfile b)
        {
            if (a == null || b == null)
            {
                return false;
            }

            if (object.ReferenceEquals(a, b))
            {
                return true;
            }

            string x = a.Address == null ? string.Empty : a.Address.Trim();
            string y = b.Address == null ? string.Empty : b.Address.Trim();

            return x.Length > 0 && string.Equals(x, y, StringComparison.OrdinalIgnoreCase);
        }
    }
}

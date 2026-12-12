using System;
using ArisenStudio.Runtime.Startup;

namespace ArisenStudio.Runtime
{
    /// <summary>
    /// The offline-start rule of D-62 (cross-area, granted in GRANT 5 of OWNERS.md): the app stays open and shows ONE concise
    /// offline notice when the internet check fails or the startup status check is Unreachable (timeout, network error, HTTP
    /// error). Smoke and headless runs never show it. Pure logic, no UI.
    /// Self-checks: Tests/SelfCheck/OfflineNoticeRulesChecks.cs.
    /// </summary>
    internal static class OfflineNoticeRules
    {
        /// <summary>True when the offline notice is shown for this start.</summary>
        /// <param name="smokeMode">Smoke or headless run: never shown.</param>
        /// <param name="internetConnected">Result of the single internet check (normal mode only).</param>
        /// <param name="status">Startup status check result; null when it was not run (no internet).</param>
        public static bool ShouldShowOnStart(bool smokeMode, bool internetConnected, ServerStatus? status)
        {
            if (smokeMode)
            {
                return false;
            }

            return !internetConnected || status == ServerStatus.Unreachable;
        }
    }
}

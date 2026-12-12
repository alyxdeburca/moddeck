#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Runtime;
using ArisenStudio.Runtime.Startup;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>Self-checks of the offline-start rule (D-62), see Runtime/OfflineNoticeRules.cs.</summary>
    internal static class OfflineNoticeRulesChecks
    {
        /// <summary>Registers the pure self-checks of this rule.</summary>
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("OfflineNotice.Rules.SmokeNeverShows", SmokeNeverShows));
            cases.Add(new SelfCheckCase("OfflineNotice.Rules.NoInternetShows", NoInternetShows));
            cases.Add(new SelfCheckCase("OfflineNotice.Rules.UnreachableShows", UnreachableShows));
            cases.Add(new SelfCheckCase("OfflineNotice.Rules.OnlineUpDoesNotShow", OnlineUpDoesNotShow));
            cases.Add(new SelfCheckCase("OfflineNotice.Rules.MaintenanceDoesNotShow", MaintenanceDoesNotShow));
        }

        private static void SmokeNeverShows()
        {
            SelfCheckAssert.True(!OfflineNoticeRules.ShouldShowOnStart(true, false, null), "smoke with no internet must not show the notice");
            SelfCheckAssert.True(!OfflineNoticeRules.ShouldShowOnStart(true, true, ServerStatus.Unreachable), "smoke with Unreachable must not show the notice");
        }

        private static void NoInternetShows()
        {
            SelfCheckAssert.True(OfflineNoticeRules.ShouldShowOnStart(false, false, null), "no internet must show the notice");
        }

        private static void UnreachableShows()
        {
            SelfCheckAssert.True(OfflineNoticeRules.ShouldShowOnStart(false, true, ServerStatus.Unreachable), "Unreachable status must show the notice (D-62)");
        }

        private static void OnlineUpDoesNotShow()
        {
            SelfCheckAssert.True(!OfflineNoticeRules.ShouldShowOnStart(false, true, ServerStatus.Up), "Up status must not show the notice");
        }

        private static void MaintenanceDoesNotShow()
        {
            SelfCheckAssert.True(!OfflineNoticeRules.ShouldShowOnStart(false, true, ServerStatus.Maintenance), "Maintenance is handled by its own box (D-63), not the offline notice");
        }
    }
}
#endif

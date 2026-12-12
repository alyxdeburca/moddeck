#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Forms.Dashboard;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Offline checks for DownloadsTotalRules (Forms/Dashboard/DashboardModels.cs): the stats fetch never runs in smoke mode (no
    /// network there), and the statistics card shows 0 until the stats are known. Pure: no network, no controls. Not compiled or run
    /// when written.
    /// Registration: <c>DownloadsTotalChecks.AddTo(cases);</c> in SelfCheckRunner.Run, and
    /// <c>Tests\SelfCheck\DownloadsTotalChecks.cs</c> as a Compile line in the csproj (see REQUESTS.md, Bonnard).
    /// </summary>
    internal static class DownloadsTotalChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("DownloadsTotal.ShouldFetch.NeverInSmokeMode", ShouldFetchNeverInSmokeMode));
            cases.Add(new SelfCheckCase("DownloadsTotal.ShouldFetch.OnNormalStart", ShouldFetchOnNormalStart));
            cases.Add(new SelfCheckCase("DownloadsTotal.ValueOf.ZeroUntilKnown", ValueZeroUntilKnown));
            cases.Add(new SelfCheckCase("DownloadsTotal.ValueOf.StatsTotalWhenKnown", ValueStatsTotalWhenKnown));
            cases.Add(new SelfCheckCase("DownloadsTotal.ValueOf.ZeroTotalStaysZero", ValueZeroTotalStaysZero));
        }

        private static void ShouldFetchNeverInSmokeMode()
        {
            // Rule: ShouldFetch(smokeMode) = !smokeMode. Smoke: true -> false.
            SelfCheckAssert.Equal("False", DownloadsTotalRules.ShouldFetch(true).ToString(), "smoke mode makes no network call");
        }

        private static void ShouldFetchOnNormalStart()
        {
            // Rule: not smoke -> true, so the one background fetch starts.
            SelfCheckAssert.Equal("True", DownloadsTotalRules.ShouldFetch(false).ToString(), "normal start fetches once");
        }

        private static void ValueZeroUntilKnown()
        {
            // Rule: hasStats false -> 0, whatever the number says (the fetch has not finished or failed).
            SelfCheckAssert.Equal("0", DownloadsTotalRules.ValueOf(false, 123).ToString(), "no stats yet shows 0");
        }

        private static void ValueStatsTotalWhenKnown()
        {
            // Rule: hasStats true -> the total as a long: 123.
            SelfCheckAssert.Equal("123", DownloadsTotalRules.ValueOf(true, 123).ToString(), "known stats show the total");
        }

        private static void ValueZeroTotalStaysZero()
        {
            // Rule: hasStats true with a total of 0 -> 0.
            SelfCheckAssert.Equal("0", DownloadsTotalRules.ValueOf(true, 0).ToString(), "a known zero total shows 0");
        }
    }
}
#endif

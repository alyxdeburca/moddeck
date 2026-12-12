#if SELFCHECK
using System.Collections.Generic;
using ArisenStudio.Extensions;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Pure checks for the owner decision rows that Lam's area held (GRANT 22, Beckmann): D-10, the smoke-download guard.
    /// Settled text (DECISIONS-SETTLED.md): "Keep b108 smoke-download guard (shipped in Wave 0)". No network is used.
    /// Registration: <c>DecisionRowsChecks.AddTo(cases);</c> in SelfCheckRunner.Run, and
    /// <c>Tests\SelfCheck\DecisionRowsChecks.cs</c> in the csproj (both added by Beckmann under GRANT 22).
    /// </summary>
    internal static class DecisionRowsChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("Decision.D10.ShouldDownloadOnlyWhenNetworkEnabled", ShouldDownloadOnlyWhenNetworkEnabled));
            cases.Add(new SelfCheckCase("Decision.D10.NetworkEnabledByDefault", NetworkEnabledByDefault));
            cases.Add(new SelfCheckCase("Decision.D124.SaveRefusesColonAndSlash", SaveRefusesColonAndSlash));
            cases.Add(new SelfCheckCase("Decision.D124.PlainNameSaves", PlainNameSaves));
        }

        // D-124: opening a legacy name with ':' or '/' is allowed (settings load does not check names); saving needs a safe name.
        private static void SaveRefusesColonAndSlash()
        {
            SelfCheckAssert.True(!CustomModRules.IsSafeName("Mod: Ultimate"), "a colon is refused on save (D-124, D-21)");
            SelfCheckAssert.True(!CustomModRules.IsSafeName("Mod/Part 2"), "a slash is refused on save (D-124, D-21)");
        }

        private static void PlainNameSaves()
        {
            SelfCheckAssert.True(CustomModRules.IsSafeName("Plain Mod 2"), "a plain name is accepted on save");
        }

        private static void ShouldDownloadOnlyWhenNetworkEnabled()
        {
            SelfCheckAssert.True(!HttpExtensions.ShouldDownload(true), "smoke run (network disabled): no download starts (D-10)");
            SelfCheckAssert.True(HttpExtensions.ShouldDownload(false), "normal run: a download may start");
        }

        private static void NetworkEnabledByDefault()
        {
            SelfCheckAssert.True(!HttpExtensions.NetworkDisabled, "the flag is false until a smoke run sets it");
        }
    }
}
#endif

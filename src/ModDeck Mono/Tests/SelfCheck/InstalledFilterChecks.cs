#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Forms.Pages;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for the Installed Files filter rules (ledger MW1-140 to MW1-142). Canned rows only: no settings, catalogue,
    /// console, network or window is used. Registration: add <c>InstalledFilterChecks.AddTo(cases);</c> after
    /// <c>IntegrationChecks.AddTo(cases);</c> in SelfCheckRunner.Run, and add <c>Tests\SelfCheck\InstalledFilterChecks.cs</c>
    /// to the csproj. Not compiled or run when written (no Mono on the drafting host).
    /// </summary>
    internal static class InstalledFilterChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("InstalledFilter.IsIgnorable", IsIgnorableValues));
            cases.Add(new SelfCheckCase("InstalledFilter.Options.DistinctSortedNoIgnored", OptionsDistinctSorted));
            cases.Add(new SelfCheckCase("InstalledFilter.Options.FromCannedRows", OptionsFromCannedRows));
            cases.Add(new SelfCheckCase("InstalledFilter.Tokens.RegionSplit", RegionTokensSplit));
            cases.Add(new SelfCheckCase("InstalledFilter.Tokens.VersionSplit", VersionTokensSplit));
            cases.Add(new SelfCheckCase("InstalledFilter.FormatRegion.Default", FormatRegionDefault));
            cases.Add(new SelfCheckCase("InstalledFilter.RowPasses.AllMatchesEveryRow", AllMatchesEveryRow));
            cases.Add(new SelfCheckCase("InstalledFilter.RowPasses.ModTypeExactIgnoreCase", ModTypeExactIgnoreCase));
            cases.Add(new SelfCheckCase("InstalledFilter.RowPasses.RegionMatchesAnyToken", RegionMatchesAnyToken));
            cases.Add(new SelfCheckCase("InstalledFilter.RowPasses.VersionExactNoSubstring", VersionExactNoSubstring));
            cases.Add(new SelfCheckCase("InstalledFilter.RowPasses.CombinedThreeChoices", CombinedThreeChoices));
            cases.Add(new SelfCheckCase("InstalledFilter.RowPasses.RowWithoutValueOnlyPassesAll", RowWithoutValue));
        }

        /// <summary>
        /// Five canned rows, in this order: R1 Mod/USA/1.00 (PS3); R2 Homebrew/EUR/USA/1.01/1.02 (PS3); R3 homebrew/n/a/no version
        /// (PS4, custom); R4 "Mod/Homebrew"/"-"/"n/a" (PS4); R5 Mod/PAL/2.00 (Xbox 360).
        /// </summary>
        private static List<InstalledRowInfo> Canned()
        {
            return new List<InstalledRowInfo>
            {
                new InstalledRowInfo { Key = "1|A|1|mod", ProfileId = 1, ProfileName = "Console A", PlatformText = "PS3", CategoryTitle = "Games", Name = "Alpha Game Mod", ModType = "Mod", Region = "USA", Version = "1.00", TotalFiles = 2, DateInstalled = new DateTime(2024, 1, 1) },
                new InstalledRowInfo { Key = "1|A|2|mod", ProfileId = 1, ProfileName = "Console A", PlatformText = "PS3", CategoryTitle = "Games", Name = "Beta Tool", ModType = "Homebrew", Region = "EUR/USA", Version = "1.01/1.02", TotalFiles = 1, DateInstalled = new DateTime(2024, 2, 1) },
                new InstalledRowInfo { Key = "2|B|3|custom", ProfileId = 2, ProfileName = "Console B", PlatformText = "PS4", CategoryTitle = "Homebrew", Name = "Gamma Cheat Pack", ModType = "homebrew", Region = "n/a", Version = null, TotalFiles = 3, DateInstalled = new DateTime(2024, 3, 1) },
                new InstalledRowInfo { Key = "2|B|4|mod", ProfileId = 2, ProfileName = "Console B", PlatformText = "PS4", CategoryTitle = "Games", Name = "Delta Save Tool", ModType = "Mod/Homebrew", Region = "-", Version = "n/a", TotalFiles = 1, DateInstalled = new DateTime(2024, 4, 1) },
                new InstalledRowInfo { Key = "3|C|5|mod", ProfileId = 3, ProfileName = "Xbox Console", PlatformText = "Xbox 360", CategoryTitle = "Games", Name = "Epsilon Xbox Mod", ModType = "Mod", Region = "PAL", Version = "2.00", TotalFiles = 4, DateInstalled = new DateTime(2024, 5, 1) }
            };
        }

        /// <summary>The names of the canned rows that pass, in row order, joined with "|".</summary>
        private static string Passing(string modType, string region, string version)
        {
            List<string> names = new List<string>();
            foreach (InstalledRowInfo row in Canned())
            {
                if (InstalledFilterRules.RowPasses(row, modType, region, version))
                {
                    names.Add(row.Name);
                }
            }

            return string.Join("|", names.ToArray());
        }

        private static void IsIgnorableValues()
        {
            SelfCheckAssert.True(InstalledFilterRules.IsIgnorable(null), "null is ignorable");
            SelfCheckAssert.True(InstalledFilterRules.IsIgnorable(""), "empty is ignorable");
            SelfCheckAssert.True(InstalledFilterRules.IsIgnorable("   "), "blank is ignorable");
            SelfCheckAssert.True(InstalledFilterRules.IsIgnorable("-"), "dash is ignorable");
            SelfCheckAssert.True(InstalledFilterRules.IsIgnorable("n/a"), "n/a is ignorable");
            SelfCheckAssert.True(InstalledFilterRules.IsIgnorable("N/A"), "N/A is ignorable (ignoring case)");
            SelfCheckAssert.True(InstalledFilterRules.IsIgnorable("All"), "all is ignorable (ignoring case)");
            SelfCheckAssert.True(!InstalledFilterRules.IsIgnorable("USA"), "USA is not ignorable");
            SelfCheckAssert.True(!InstalledFilterRules.IsIgnorable("1.00"), "a version is not ignorable");
        }

        private static void OptionsDistinctSorted()
        {
            List<string> options = InstalledFilterRules.Options(new[] { "Mod", "homebrew", "MOD", null, "", "n/a", "-", "all", "Homebrew " });
            SelfCheckAssert.Equal(2, options.Count, "distinct count");
            SelfCheckAssert.Equal("homebrew", options[0], "first option (sorted, ignoring case)");
            SelfCheckAssert.Equal("Mod", options[1], "second option keeps its first spelling");
        }

        private static void OptionsFromCannedRows()
        {
            List<InstalledRowInfo> rows = Canned();
            List<string> modTypes = new List<string>();
            List<string> regions = new List<string>();
            List<string> versions = new List<string>();
            foreach (InstalledRowInfo row in rows)
            {
                modTypes.Add(row.ModType);
                regions.AddRange(InstalledFilterRules.RegionTokens(row.Region));
                versions.AddRange(InstalledFilterRules.VersionTokens(row.Version));
            }

            SelfCheckAssert.Equal("Homebrew|Mod|Mod/Homebrew", string.Join("|", InstalledFilterRules.Options(modTypes).ToArray()), "mod type choices");
            SelfCheckAssert.Equal("EUR|PAL|USA", string.Join("|", InstalledFilterRules.Options(regions).ToArray()), "region choices");
            SelfCheckAssert.Equal("1.00|1.01|1.02|2.00", string.Join("|", InstalledFilterRules.Options(versions).ToArray()), "version choices");
        }

        private static void RegionTokensSplit()
        {
            SelfCheckAssert.Equal("EUR|USA", string.Join("|", InstalledFilterRules.RegionTokens("EUR/USA").ToArray()), "slash split");
            SelfCheckAssert.Equal("USA", string.Join("|", InstalledFilterRules.RegionTokens("USA USA").ToArray()), "repeat removed");
            SelfCheckAssert.Equal(0, InstalledFilterRules.RegionTokens("n/a").Count, "n/a gives no region");
            SelfCheckAssert.Equal(0, InstalledFilterRules.RegionTokens(null).Count, "null gives no region");
        }

        private static void VersionTokensSplit()
        {
            SelfCheckAssert.Equal("1.01|1.02", string.Join("|", InstalledFilterRules.VersionTokens("1.01/1.02").ToArray()), "slash split");
            SelfCheckAssert.Equal("1.00", string.Join("|", InstalledFilterRules.VersionTokens(" 1.00 ").ToArray()), "trimmed");
            SelfCheckAssert.Equal(0, InstalledFilterRules.VersionTokens("n/a").Count, "n/a gives no version");
            SelfCheckAssert.Equal(0, InstalledFilterRules.VersionTokens(null).Count, "null gives no version");
        }

        private static void FormatRegionDefault()
        {
            SelfCheckAssert.Equal("n/a", InstalledFilterRules.FormatRegion(null), "null region");
            SelfCheckAssert.Equal("n/a", InstalledFilterRules.FormatRegion(""), "empty region");
            SelfCheckAssert.Equal("USA", InstalledFilterRules.FormatRegion("USA"), "region kept");
        }

        private static void AllMatchesEveryRow()
        {
            SelfCheckAssert.Equal("Alpha Game Mod|Beta Tool|Gamma Cheat Pack|Delta Save Tool|Epsilon Xbox Mod", Passing(null, null, null), "(All) keeps every row, including rows without a value");
        }

        private static void ModTypeExactIgnoreCase()
        {
            SelfCheckAssert.Equal("Beta Tool|Gamma Cheat Pack", Passing("homebrew", null, null), "Homebrew matches Homebrew and homebrew, not Mod/Homebrew");
            SelfCheckAssert.Equal("Alpha Game Mod|Epsilon Xbox Mod", Passing("Mod", null, null), "Mod matches Mod only");
        }

        private static void RegionMatchesAnyToken()
        {
            SelfCheckAssert.Equal("Alpha Game Mod|Beta Tool", Passing(null, "USA", null), "USA matches USA and EUR/USA");
            SelfCheckAssert.Equal("Beta Tool", Passing(null, "EUR", null), "EUR matches the EUR/USA row");
            SelfCheckAssert.Equal("Epsilon Xbox Mod", Passing(null, "PAL", null), "PAL matches the Xbox row");
        }

        private static void VersionExactNoSubstring()
        {
            SelfCheckAssert.Equal("", Passing(null, null, "1.0"), "1.0 is not a substring match for 1.00");
            SelfCheckAssert.Equal("Alpha Game Mod", Passing(null, null, "1.00"), "1.00 matches the one row");
            SelfCheckAssert.Equal("Beta Tool", Passing(null, null, "1.02"), "1.02 matches the slash-split row");
            SelfCheckAssert.Equal("Epsilon Xbox Mod", Passing(null, null, "2.00"), "2.00 matches the Xbox row");
        }

        private static void CombinedThreeChoices()
        {
            SelfCheckAssert.Equal("Alpha Game Mod", Passing("Mod", "USA", "1.00"), "all three choices match one row");
            SelfCheckAssert.Equal("", Passing("Mod", "EUR", "1.00"), "region EUR excludes the Mod row");
            SelfCheckAssert.Equal("Beta Tool", Passing("homebrew", "EUR", "1.02"), "Homebrew, EUR and 1.02 match the slash-split row");
            SelfCheckAssert.Equal("", Passing("homebrew", null, "1.00"), "version 1.00 is not on the Homebrew row");
        }

        private static void RowWithoutValue()
        {
            SelfCheckAssert.True(Passing(null, null, "1.00").IndexOf("Gamma", StringComparison.Ordinal) < 0, "row without a version is not matched by a version");
            SelfCheckAssert.True(!InstalledFilterRules.RowPasses(Canned()[2], null, null, "1.00"), "a row with no version fails a chosen version");
            SelfCheckAssert.True(InstalledFilterRules.RowPasses(Canned()[2], null, null, null), "a row with no version passes (All)");
            SelfCheckAssert.True(!InstalledFilterRules.RowPasses(Canned()[3], "Mod", null, null), "Mod/Homebrew is not the single value Mod");
            SelfCheckAssert.True(!InstalledFilterRules.RowPasses(null, null, null, null), "a null row never passes");
        }
    }
}
#endif

using System;
using System.Collections.Generic;

namespace ArisenStudio.Forms.Pages
{
    /// <summary>
    /// Pure filter rules for the Installed Files page: the Mod Type, Region and Version choices (ledger MW1-140 to MW1-142).
    /// The old page stored these three choices and never applied them (MainWindow.cs:2705-2730; the filter method at
    /// MainWindow.cs:2920-3000 reads only platform, category, name, total files and date). Here the choices are matched
    /// against the row's own values. No controls, no settings, no network.
    /// Ignored values follow <c>LibraryFields.IsIgnorable</c> (Forms/Pages/Library/LibraryLayout.cs:224-231): blank, "-",
    /// "n/a" and "all". Region is split on spaces and slashes and version on slashes, as the library does for Xbox layouts
    /// (LibraryLayout.cs:238-270). Mod type is matched as one whole value, as the library does.
    /// </summary>
    internal static class InstalledFilterRules
    {
        /// <summary>The region shown and matched when a download has none (old MainWindow.cs:2853, 2870, 2983).</summary>
        public const string NoRegion = "n/a";

        /// <summary>True for a value that is never offered as a choice and never matches: blank, "-", "n/a" or "all".</summary>
        public static bool IsIgnorable(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return true;
            }

            string text = value.Trim();
            return text == "-" || PageUi.EqualsIgnoreCase(text, "n/a") || PageUi.EqualsIgnoreCase(text, "all");
        }

        /// <summary>The region text for a download: "n/a" when it is empty or null, as the old grid showed it.</summary>
        public static string FormatRegion(string region)
        {
            return string.IsNullOrEmpty(region) ? NoRegion : region;
        }

        /// <summary>The matchable regions of a row: split on spaces and slashes, ignorable and repeated parts left out.</summary>
        public static List<string> RegionTokens(string region)
        {
            return Tokens(region, new[] { ' ', '/' });
        }

        /// <summary>The matchable versions of a row: split on slashes, ignorable and repeated parts left out.</summary>
        public static List<string> VersionTokens(string version)
        {
            return Tokens(version, new[] { '/' });
        }

        /// <summary>
        /// The choices for one filter: the given values, trimmed, without ignorable values, without repeats (ignoring case),
        /// sorted ignoring case. The first spelling of a repeated value is kept.
        /// </summary>
        public static List<string> Options(IEnumerable<string> values)
        {
            List<string> result = new List<string>();
            if (values == null)
            {
                return result;
            }

            foreach (string value in values)
            {
                if (IsIgnorable(value))
                {
                    continue;
                }

                string text = value.Trim();
                if (!ContainsIgnoreCase(result, text))
                {
                    result.Add(text);
                }
            }

            result.Sort(StringComparer.CurrentCultureIgnoreCase);
            return result;
        }

        /// <summary>True when the choice is null ("(All)") or equals one of the tokens, ignoring case. Never a substring match.</summary>
        public static bool HasToken(IList<string> tokens, string chosen)
        {
            if (chosen == null)
            {
                return true;
            }

            foreach (string token in tokens)
            {
                if (PageUi.EqualsIgnoreCase(token, chosen))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// True when the row passes the three choices. A null choice means "(All)" and passes every row, including rows
        /// with no value. A row with no value never matches a chosen value.
        /// </summary>
        public static bool RowPasses(InstalledRowInfo row, string modType, string region, string version)
        {
            if (row == null)
            {
                return false;
            }

            if (modType != null && (IsIgnorable(row.ModType) || !PageUi.EqualsIgnoreCase(row.ModType.Trim(), modType)))
            {
                return false;
            }

            if (!HasToken(RegionTokens(row.Region), region))
            {
                return false;
            }

            return HasToken(VersionTokens(row.Version), version);
        }

        private static List<string> Tokens(string text, char[] separators)
        {
            List<string> result = new List<string>();
            if (IsIgnorable(text))
            {
                return result;
            }

            foreach (string part in text.Split(separators, StringSplitOptions.RemoveEmptyEntries))
            {
                string token = part.Trim();
                if (!IsIgnorable(token) && !ContainsIgnoreCase(result, token))
                {
                    result.Add(token);
                }
            }

            return result;
        }

        private static bool ContainsIgnoreCase(List<string> values, string text)
        {
            foreach (string value in values)
            {
                if (PageUi.EqualsIgnoreCase(value, text))
                {
                    return true;
                }
            }

            return false;
        }
    }
}

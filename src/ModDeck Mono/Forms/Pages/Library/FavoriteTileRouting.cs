using System;
using System.Collections.Generic;
using ArisenStudio.Forms.Dashboard;
using ArisenStudio.Shell;

namespace ArisenStudio.Forms.Pages.Library
{
    /// <summary>
    /// Where a click on an "Our Favorite Games" tile goes, and which rows the page keeps (ledger MW1-097).
    /// Pure: no controls and no database, so the rules can be checked offline (see Tests/SelfCheck/FavoriteTileChecks.cs).
    /// The old app set the Game filter to the category title on PS3 and Xbox 360 (MainWindow.cs:1674, 1695). The rows carry
    /// the same title in <see cref="LibraryRowInfo.Category"/>, so the filter matches on the title, ignoring case, as
    /// PageUi.EqualsIgnoreCase does for every filter.
    /// </summary>
    internal static class FavoriteTileRouting
    {
        /// <summary>The page to open and the category text to keep. CategoryTitle is null when the tile should show every row.</summary>
        internal sealed class Target
        {
            public Target(string pageKey, string categoryTitle)
            {
                PageKey = pageKey;
                CategoryTitle = categoryTitle;
            }

            /// <summary>ShellPageKeys.GameMods for PS3 and Xbox 360, ShellPageKeys.Homebrew for PS4.</summary>
            public string PageKey { get; private set; }

            /// <summary>The trimmed category title, or null when the title is blank.</summary>
            public string CategoryTitle { get; private set; }
        }

        /// <summary>
        /// The page for a favourite tile. PS4 favourites are homebrew categories (ledger MW1-095), so they open Homebrew.
        /// The PS4 Game Mods leaf would redirect to Homebrew anyway (ShellController.ResolvePageKey), so the key is chosen here.
        /// </summary>
        public static Target Resolve(DashboardPlatform platform, string categoryTitle)
        {
            string pageKey = platform == DashboardPlatform.PS4 ? ShellPageKeys.Homebrew : ShellPageKeys.GameMods;
            return new Target(pageKey, NormalizeTitle(categoryTitle));
        }

        /// <summary>Trims a title. Returns null for null, empty or white-space text.</summary>
        public static string NormalizeTitle(string title)
        {
            if (title == null)
            {
                return null;
            }
            string trimmed = title.Trim();
            return trimmed.Length == 0 ? null : trimmed;
        }

        /// <summary>
        /// Finds the filter list item for a category title. An exact (case-sensitive) match wins; otherwise the first value
        /// equal to the title ignoring case is returned. Returns null when no value matches (the page then shows every row).
        /// </summary>
        /// <param name="values">The filter list items, without the (All) entry.</param>
        /// <param name="wanted">The category title from the tile.</param>
        public static string FindFilterValue(IList<string> values, string wanted)
        {
            string text = NormalizeTitle(wanted);
            if (text == null || values == null)
            {
                return null;
            }

            string caseMatch = null;
            foreach (string value in values)
            {
                if (value == null)
                {
                    continue;
                }
                if (string.Equals(value, text, StringComparison.Ordinal))
                {
                    return value;
                }
                if (caseMatch == null && string.Equals(value.Trim(), text, StringComparison.OrdinalIgnoreCase))
                {
                    caseMatch = value;
                }
            }
            return caseMatch;
        }

        /// <summary>
        /// Number of filter list items equal to the title ignoring case. More than one means the list holds the same title in
        /// different letter case; the filter then keeps all of them (the old code kept only the first category with the title).
        /// </summary>
        public static int CountMatches(IList<string> values, string wanted)
        {
            string text = NormalizeTitle(wanted);
            int count = 0;
            if (text == null || values == null)
            {
                return count;
            }
            foreach (string value in values)
            {
                if (value != null && string.Equals(value.Trim(), text, StringComparison.OrdinalIgnoreCase))
                {
                    count++;
                }
            }
            return count;
        }
    }
}

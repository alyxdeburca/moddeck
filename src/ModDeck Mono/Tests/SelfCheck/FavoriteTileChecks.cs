#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Forms.Dashboard;
using ArisenStudio.Forms.Pages.Library;
using ArisenStudio.Shell;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Offline checks for the favourite game tile routing (ledger MW1-097): the page key, the category title kept, and the
    /// filter list lookup. Canned lists only: no database, no controls, no network. Not compiled or run when written
    /// (no Mono on the drafting host).
    /// Registration: add <c>FavoriteTileChecks.AddTo(cases);</c> to SelfCheckRunner.Run after IntegrationChecks.AddTo, and
    /// add <c>Tests\SelfCheck\FavoriteTileChecks.cs</c> to the csproj.
    /// </summary>
    internal static class FavoriteTileChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            // Routing: page key and the category kept
            cases.Add(new SelfCheckCase("FavoriteTiles.Route.PS3.OpensGameMods", RoutePs3));
            cases.Add(new SelfCheckCase("FavoriteTiles.Route.Xbox360.OpensGameMods", RouteXbox));
            cases.Add(new SelfCheckCase("FavoriteTiles.Route.PS4.OpensHomebrew", RoutePs4));
            cases.Add(new SelfCheckCase("FavoriteTiles.Route.BlankTitle.ShowsAll", RouteBlankTitle));
            cases.Add(new SelfCheckCase("FavoriteTiles.Route.PaddedTitle.Trimmed", RoutePaddedTitle));

            // Filter list lookup
            cases.Add(new SelfCheckCase("FavoriteTiles.Find.GameWithSeveralMods", FindSeveralMods));
            cases.Add(new SelfCheckCase("FavoriteTiles.Find.GameWithNoMods", FindNoMods));
            cases.Add(new SelfCheckCase("FavoriteTiles.Find.MixedCaseTitle", FindMixedCase));
            cases.Add(new SelfCheckCase("FavoriteTiles.Find.DuplicateTitleDifferentCase", FindDuplicateCase));
            cases.Add(new SelfCheckCase("FavoriteTiles.Find.DuplicateTitleSameText", FindDuplicateSameText));
            cases.Add(new SelfCheckCase("FavoriteTiles.Find.EmptyList", FindEmptyList));
        }

        private static void RoutePs3()
        {
            FavoriteTileRouting.Target target = FavoriteTileRouting.Resolve(DashboardPlatform.PS3, "Game A");
            SelfCheckAssert.Equal<string>(ShellPageKeys.GameMods, target.PageKey, "PS3 page key");
            SelfCheckAssert.Equal<string>("Game A", target.CategoryTitle, "PS3 category title");
        }

        private static void RouteXbox()
        {
            FavoriteTileRouting.Target target = FavoriteTileRouting.Resolve(DashboardPlatform.Xbox360, "Game A");
            SelfCheckAssert.Equal<string>(ShellPageKeys.GameMods, target.PageKey, "Xbox 360 page key");
            SelfCheckAssert.Equal<string>("Game A", target.CategoryTitle, "Xbox 360 category title");
        }

        private static void RoutePs4()
        {
            FavoriteTileRouting.Target target = FavoriteTileRouting.Resolve(DashboardPlatform.PS4, "Homebrew Cat");
            SelfCheckAssert.Equal<string>(ShellPageKeys.Homebrew, target.PageKey, "PS4 page key");
            SelfCheckAssert.Equal<string>("Homebrew Cat", target.CategoryTitle, "PS4 category title");
        }

        private static void RouteBlankTitle()
        {
            FavoriteTileRouting.Target nullTitle = FavoriteTileRouting.Resolve(DashboardPlatform.PS3, null);
            SelfCheckAssert.Equal<string>(ShellPageKeys.GameMods, nullTitle.PageKey, "null title still opens the page");
            SelfCheckAssert.Equal<string>(null, nullTitle.CategoryTitle, "null title keeps no category");

            FavoriteTileRouting.Target spaces = FavoriteTileRouting.Resolve(DashboardPlatform.Xbox360, "   ");
            SelfCheckAssert.Equal<string>(null, spaces.CategoryTitle, "white-space title keeps no category");
        }

        private static void RoutePaddedTitle()
        {
            FavoriteTileRouting.Target target = FavoriteTileRouting.Resolve(DashboardPlatform.PS4, "  Emulators ");
            SelfCheckAssert.Equal<string>("Emulators", target.CategoryTitle, "padded title is trimmed");
        }

        private static void FindSeveralMods()
        {
            // Canned filter list of a Game Mods page: three games with mods, in the order the page builds them.
            List<string> values = new List<string> { "Game A", "Game B", "Game C" };
            SelfCheckAssert.Equal<string>("Game B", FavoriteTileRouting.FindFilterValue(values, "Game B"), "game with several mods is found");
            SelfCheckAssert.Equal<int>(1, FavoriteTileRouting.CountMatches(values, "Game B"), "one entry for Game B");
        }

        private static void FindNoMods()
        {
            // The list only holds games that have mods; a tile for a game with no mods matches nothing.
            List<string> values = new List<string> { "Game A", "Game C" };
            SelfCheckAssert.Equal<string>(null, FavoriteTileRouting.FindFilterValue(values, "Game B"), "game with no mods is not found");
            SelfCheckAssert.Equal<int>(0, FavoriteTileRouting.CountMatches(values, "Game B"), "no entries for Game B");
        }

        private static void FindMixedCase()
        {
            List<string> values = new List<string> { "Ratchet & Clank", "Uncharted" };
            SelfCheckAssert.Equal<string>("Ratchet & Clank", FavoriteTileRouting.FindFilterValue(values, "RATCHET & clank"), "mixed-case title returns the list item");
            SelfCheckAssert.Equal<string>("Ratchet & Clank", FavoriteTileRouting.FindFilterValue(values, "  ratchet & clank "), "padded mixed-case title is found");
        }

        private static void FindDuplicateCase()
        {
            // Two list items that differ only by case: the exact match wins, and the count shows the duplicate.
            List<string> values = new List<string> { "Dup Title", "dup title", "Other" };
            SelfCheckAssert.Equal<string>("dup title", FavoriteTileRouting.FindFilterValue(values, "dup title"), "exact-case item wins");
            SelfCheckAssert.Equal<string>("Dup Title", FavoriteTileRouting.FindFilterValue(values, "DUP TITLE"), "first case-insensitive item when no exact match");
            SelfCheckAssert.Equal<int>(2, FavoriteTileRouting.CountMatches(values, "DUP TITLE"), "two items match ignoring case");
        }

        private static void FindDuplicateSameText()
        {
            // Two categories with the same title show as one list item (the list is distinct), so the filter keeps both
            // categories' rows. The old code kept only the first category with that title (GetCategoryByTitle).
            List<string> values = new List<string> { "Same Title", "Other" };
            SelfCheckAssert.Equal<string>("Same Title", FavoriteTileRouting.FindFilterValue(values, "Same Title"), "shared title is found once");
            SelfCheckAssert.Equal<int>(1, FavoriteTileRouting.CountMatches(values, "Same Title"), "one list item for the shared title");
        }

        private static void FindEmptyList()
        {
            SelfCheckAssert.Equal<string>(null, FavoriteTileRouting.FindFilterValue(new List<string>(), "Game A"), "empty list finds nothing");
            SelfCheckAssert.Equal<string>(null, FavoriteTileRouting.FindFilterValue(null, "Game A"), "null list finds nothing");
            SelfCheckAssert.Equal<string>(null, FavoriteTileRouting.FindFilterValue(new List<string> { "Game A" }, "  "), "blank title finds nothing");
        }
    }
}
#endif

#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Services.Adapters;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Pure checks for the webMAN games listing parser and the mount address rules (Delaunay, 2026-11-28). The sample pages
    /// are hand-written from the shapes the old launcher implies (game links to mount.ps3, the search box and menu by id).
    /// The real page markup is UNVERIFIED: a PS3 is needed. No network is used.
    /// Not compiled or run when written (no Mono on the drafting host). Registration: see REQUESTS.md (Feininger).
    /// </summary>
    internal static class WebManGamesPageChecks
    {
        private const string Console = "192.168.0.69";

        private const string SamplePage =
            "<html><body><div id=\"search\"><input type=\"text\"></div>" +
            "<ul id=\"iwrap\">" +
            "<li><a href=\"/mount.ps3/dev_hdd0/GAMES/BLUS30001-[Sample Game]\"><img src=\"/covers/BLUS30001.jpg\"> Sample Game</a></li>" +
            "<li><a href='mount.ps3/dev_hdd0/GAMES/BLES00100-[Other &amp; Friends]'>Other &amp; Friends</a></li>" +
            "<li><a href=\"/mount_ps3//dev_usb000/PS3ISO/Third%20Game.iso\">Third Game</a></li>" +
            "<li><a href=\"/index.ps3\">Back to menu</a></li>" +
            "</ul><div id=\"menu-icon\">menu</div></body></html>";

        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("WebManGames.Parse.FindsMountLinksOnly", ParseFindsMountLinksOnly));
            cases.Add(new SelfCheckCase("WebManGames.Parse.DecodesTitleText", ParseDecodesTitleText));
            cases.Add(new SelfCheckCase("WebManGames.Parse.KeepsIconAddress", ParseKeepsIconAddress));
            cases.Add(new SelfCheckCase("WebManGames.Parse.DropsDuplicateAddresses", ParseDropsDuplicates));
            cases.Add(new SelfCheckCase("WebManGames.Parse.TitleFallbackToSegment", ParseTitleFallbackToSegment));
            cases.Add(new SelfCheckCase("WebManGames.Parse.EmptyAndGarbageGiveNoGames", ParseEmptyAndGarbage));
            cases.Add(new SelfCheckCase("WebManGames.Parse.BrokenMarkupReadsAsFarAsItGoes", ParseBrokenMarkup));
            cases.Add(new SelfCheckCase("WebManGames.Resolve.RelativeLinkUsesConsole", ResolveRelativeLink));
            cases.Add(new SelfCheckCase("WebManGames.Resolve.RefusesOtherHost", ResolveRefusesOtherHost));
            cases.Add(new SelfCheckCase("WebManGames.Resolve.RefusesTraversalAndNonMount", ResolveRefusesTraversalAndNonMount));
            cases.Add(new SelfCheckCase("WebManGames.Urls.GamesPlayAndListing", UrlsGamesPlayAndListing));
        }

        private static void ParseFindsMountLinksOnly()
        {
            List<WebManGameEntry> games = WebManGamesPage.Parse(SamplePage, Console);

            SelfCheckAssert.Equal(3, games.Count, "three mount links are games; the menu link is not");
            SelfCheckAssert.Equal("http://" + Console + "/mount.ps3/dev_hdd0/GAMES/BLUS30001-[Sample Game]", games[0].Url, "relative mount link resolved to the console");
            SelfCheckAssert.Equal("http://" + Console + "/mount.ps3/dev_hdd0/GAMES/BLES00100-[Other & Friends]", games[1].Url, "single-quoted href is read");
            SelfCheckAssert.Equal("http://" + Console + "/mount_ps3//dev_usb000/PS3ISO/Third%20Game.iso", games[2].Url, "mount_ps3 form is read and the path is kept as written");
        }

        private static void ParseDecodesTitleText()
        {
            List<WebManGameEntry> games = WebManGamesPage.Parse(SamplePage, Console);

            SelfCheckAssert.Equal("Sample Game", games[0].Title, "the title is the link text with the image tag removed and spaces trimmed");
            SelfCheckAssert.Equal("Other & Friends", games[1].Title, "&amp; in the title is decoded");
        }

        private static void ParseKeepsIconAddress()
        {
            List<WebManGameEntry> games = WebManGamesPage.Parse(SamplePage, Console);

            SelfCheckAssert.Equal("/covers/BLUS30001.jpg", games[0].IconUrl, "the image address of the link is kept (not fetched)");
            SelfCheckAssert.True(games[1].IconUrl == null, "a link without an image has no icon address");
        }

        private static void ParseDropsDuplicates()
        {
            const string page = "<a href=\"/mount.ps3/x\">One</a><a href=\"/mount.ps3/x\">One again</a>";
            List<WebManGameEntry> games = WebManGamesPage.Parse(page, Console);

            SelfCheckAssert.Equal(1, games.Count, "the same mount address is listed once");
        }

        private static void ParseTitleFallbackToSegment()
        {
            const string page = "<a href=\"/mount.ps3/dev_hdd0/GAMES/BLUS-%5BNo%20Title%5D\"></a>";
            List<WebManGameEntry> games = WebManGamesPage.Parse(page, Console);

            SelfCheckAssert.Equal(1, games.Count, "an empty link text still lists the game");
            SelfCheckAssert.Equal("BLUS-[No Title]", games[0].Title, "with no text the last path segment is the title, unescaped");

            const string titled = "<a href=\"/mount.ps3/x\" title=\"From attribute\"></a>";
            SelfCheckAssert.Equal("From attribute", WebManGamesPage.Parse(titled, Console)[0].Title, "with no text the title attribute is used next");
        }

        private static void ParseEmptyAndGarbage()
        {
            SelfCheckAssert.Equal(0, WebManGamesPage.Parse(null, Console).Count, "a null page gives no games");
            SelfCheckAssert.Equal(0, WebManGamesPage.Parse(string.Empty, Console).Count, "an empty page gives no games");
            SelfCheckAssert.Equal(0, WebManGamesPage.Parse("<html>no links</html>", Console).Count, "a page without links gives no games");
            SelfCheckAssert.Equal(0, WebManGamesPage.Parse("<a href=\"/mount.ps3/x\">x</a>", null).Count, "no console address gives no games");
        }

        private static void ParseBrokenMarkup()
        {
            const string broken = "<a href=\"/mount.ps3/dev_hdd0/GAMES/A\">Alpha<a href=\"/mount.ps3/dev_hdd0/GAMES/B\">Beta</a>";
            List<WebManGameEntry> games = WebManGamesPage.Parse(broken, Console);

            // The first link has no close tag before the second link opens: it is read up to the first close tag, and the nested
            // link is not split out. The parser keeps the first address and does not throw.
            SelfCheckAssert.Equal(1, games.Count, "a link nested in a broken link is not split out");
            SelfCheckAssert.True(games[0].Url.EndsWith("/GAMES/A", StringComparison.Ordinal), "the first link's address is kept");
        }

        private static void ResolveRelativeLink()
        {
            string url;
            SelfCheckAssert.True(WebManGamesPage.TryResolveMountUrl(Console, "mount.ps3/dev_hdd0/GAMES/X", out url), "a relative mount link resolves");
            SelfCheckAssert.Equal("http://" + Console + "/mount.ps3/dev_hdd0/GAMES/X", url, "resolved against the console address");

            SelfCheckAssert.True(WebManGamesPage.TryResolveMountUrl(Console + ":8080", "/mount.ps3/x", out url), "a console address with a port is kept");
            SelfCheckAssert.Equal("http://" + Console + ":8080/mount.ps3/x", url, "port kept in the resolved address");
        }

        private static void ResolveRefusesOtherHost()
        {
            string url;
            SelfCheckAssert.True(!WebManGamesPage.TryResolveMountUrl(Console, "http://192.168.0.5/mount.ps3/x", out url), "an absolute link to another host is refused");
            SelfCheckAssert.True(WebManGamesPage.TryResolveMountUrl(Console, "http://" + Console + "/mount.ps3/x", out url), "an absolute link to the console is accepted");
        }

        private static void ResolveRefusesTraversalAndNonMount()
        {
            string url;
            SelfCheckAssert.True(!WebManGamesPage.TryResolveMountUrl(Console, "/mount.ps3/../../etc", out url), "'..' is refused");
            SelfCheckAssert.True(!WebManGamesPage.TryResolveMountUrl(Console, "/index.ps3", out url), "a link that is not a mount command is refused");
            SelfCheckAssert.True(!WebManGamesPage.TryResolveMountUrl(Console, "/mount.ps3/x\r\nHost: evil", out url), "a line break in the link is refused");
            SelfCheckAssert.True(!WebManGamesPage.TryResolveMountUrl(Console, string.Empty, out url), "an empty link is refused");
            SelfCheckAssert.True(!WebManGamesPage.TryResolveMountUrl(string.Empty, "/mount.ps3/x", out url), "no console address refuses");
        }

        private static void UrlsGamesPlayAndListing()
        {
            SelfCheckAssert.Equal("http://" + Console + "/games.ps3?", WebManGamesPage.GamesListUrl(Console), "listing address (games.ps3?)");
            SelfCheckAssert.Equal("http://" + Console + "/play.ps3?", WebManGamesPage.PlayUrl(Console), "play address (play.ps3?)");
        }
    }
}
#endif

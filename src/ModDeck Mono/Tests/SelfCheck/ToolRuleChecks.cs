#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Constants;
using ArisenStudio.Forms.Dialogs;
using ArisenStudio.Models.Resources;
using ArisenStudio.Runtime;
using ArisenStudio.Services.Adapters;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Pure checks (Delaunay, 2026-11-28) for rules with no test before: the profile platform combo mapping both ways, the custom
    /// mod platform list both ways, the PS4 USB archive clean-up guard (edge cases beyond Ps4UsbCopyChecks), and webMAN games
    /// listing parser edge cases. No device, no network, no file is read or written. Expectations were re-read against the code
    /// twice. Registered in SelfCheckRunner and the csproj by Delaunay (GRANT 20).
    /// </summary>
    internal static class ToolRuleChecks
    {
        private static readonly PlatformType[] ListedTypes =
        {
            PlatformType.PlayStation3Fat,
            PlatformType.PlayStation3Slim,
            PlatformType.PlayStation3SuperSlim,
            PlatformType.PlayStation4,
            PlatformType.Xbox360FatWhite,
            PlatformType.Xbox360EliteFatBlack,
            PlatformType.Xbox360Slim,
            PlatformType.Xbox360SlimE
        };

        private const string Console = "192.168.0.69";

        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("ToolRules.PlatformCombo.TypeToPositionAndBack", PlatformComboTypeRoundTrip));
            cases.Add(new SelfCheckCase("ToolRules.PlatformCombo.PositionToTypeAndBack", PlatformComboPositionRoundTrip));
            cases.Add(new SelfCheckCase("ToolRules.PlatformCombo.OutsideTheListIsRefused", PlatformComboOutside));
            cases.Add(new SelfCheckCase("ToolRules.CustomPlatform.IndexAndBack", CustomPlatformIndexRoundTrip));
            cases.Add(new SelfCheckCase("ToolRules.CustomPlatform.PlatformAndBack", CustomPlatformRoundTrip));
            cases.Add(new SelfCheckCase("ToolRules.CustomPlatform.OutsideTheListIsRefused", CustomPlatformOutside));
            cases.Add(new SelfCheckCase("ToolRules.Ps4Guard.ArchiveInsideDownloadsAllowed", Ps4ArchiveInside));
            cases.Add(new SelfCheckCase("ToolRules.Ps4Guard.SiblingFolderWithSamePrefixRefused", Ps4SiblingPrefix));
            cases.Add(new SelfCheckCase("ToolRules.Ps4Guard.NullInputsRefused", Ps4NullInputs));
            cases.Add(new SelfCheckCase("ToolRules.Ps4Guard.DownloadFolderSiblingAndRootRefused", Ps4FolderRefusals));
            cases.Add(new SelfCheckCase("ToolRules.Games.UppercaseMountCommandAccepted", GamesUppercase));
            cases.Add(new SelfCheckCase("ToolRules.Games.SameLinkInAnyCaseListedOnce", GamesCaseDuplicate));
            cases.Add(new SelfCheckCase("ToolRules.Games.SameHostWithPortAccepted", GamesSameHostPort));
            cases.Add(new SelfCheckCase("ToolRules.Games.TitleAttributeWhenTextEmpty", GamesTitleAttribute));
            cases.Add(new SelfCheckCase("ToolRules.Games.PathSegmentWhenNoText", GamesPathTitle));
            cases.Add(new SelfCheckCase("ToolRules.Games.AnchorWithoutHrefSkipped", GamesNoHref));
            cases.Add(new SelfCheckCase("ToolRules.Games.NullConsoleGivesNoGames", GamesNullConsole));
            cases.Add(new SelfCheckCase("ToolRules.Games.TrailingSlashOnConsoleResolvesCleanly", GamesTrailingSlash));
            cases.Add(new SelfCheckCase("ToolRules.Games.LineBreakInLinkRefused", GamesLineBreak));
            cases.Add(new SelfCheckCase("ToolRules.Games.NoConsoleRefusesResolve", GamesNoConsoleResolve));
            cases.Add(new SelfCheckCase("ToolRules.PackageRead.NameAndContentId", PackageReadNameAndContentId));
            cases.Add(new SelfCheckCase("ToolRules.PackageRead.NameOnly", PackageReadNameOnly));
            cases.Add(new SelfCheckCase("ToolRules.PackageRead.IncludeRap", PackageReadIncludeRap));
            cases.Add(new SelfCheckCase("ToolRules.XboxSerialBox.ConsoleSerial", XboxSerialBoxConsole));
            cases.Add(new SelfCheckCase("ToolRules.XboxSerialBox.MotherboardSerial", XboxSerialBoxMotherboard));
            cases.Add(new SelfCheckCase("ToolRules.NameRefusal.BlankPackageNames", NameRefusalBlankPackage));
            cases.Add(new SelfCheckCase("ToolRules.NameRefusal.EmptyCreatorNames", NameRefusalEmptyCreator));
            cases.Add(new SelfCheckCase("ToolRules.CatalogueDeadline.Is30Seconds", CatalogueDeadlineIs30Seconds));
            cases.Add(new SelfCheckCase("ToolRules.CatalogueDeadline.HasPassedAt30", CatalogueDeadlineHasPassedAt30));
            cases.Add(new SelfCheckCase("ToolRules.CatalogueDeadline.RemainingNeverNegative", CatalogueDeadlineRemainingNeverNegative));
        }

        // ---- Profile platform combo ----

        private static void PlatformComboTypeRoundTrip()
        {
            Platform[] expectedPlatforms =
            {
                Platform.PS3, Platform.PS3, Platform.PS3, Platform.PS4,
                Platform.XBOX360, Platform.XBOX360, Platform.XBOX360, Platform.XBOX360
            };

            for (int i = 0; i < ListedTypes.Length; i++)
            {
                int position = NewProfileDialog.PlatformComboIndex(ListedTypes[i]);
                SelfCheckAssert.True(position == i, "type " + ListedTypes[i] + " is at position " + i + " (got " + position + ")");

                PlatformType type;
                Platform platform;
                SelfCheckAssert.True(NewProfileDialog.TryPlatformForComboIndex(position, out type, out platform), "position " + position + " is listed");
                SelfCheckAssert.Equal(ListedTypes[i], type, "position " + position + " gives back the same type");
                SelfCheckAssert.Equal(expectedPlatforms[i], platform, "position " + position + " gives its platform");
            }
        }

        private static void PlatformComboPositionRoundTrip()
        {
            for (int position = 0; position < ListedTypes.Length; position++)
            {
                PlatformType type;
                Platform platform;
                SelfCheckAssert.True(NewProfileDialog.TryPlatformForComboIndex(position, out type, out platform), "position " + position + " is listed");
                SelfCheckAssert.Equal(position, NewProfileDialog.PlatformComboIndex(type), "type from position " + position + " goes back to it");
            }
        }

        private static void PlatformComboOutside()
        {
            PlatformType type;
            Platform platform;

            SelfCheckAssert.True(!NewProfileDialog.TryPlatformForComboIndex(8, out type, out platform), "position 8 is not listed");
            SelfCheckAssert.True(!NewProfileDialog.TryPlatformForComboIndex(-1, out type, out platform), "position -1 is not listed");
            SelfCheckAssert.Equal(-1, NewProfileDialog.PlatformComboIndex((PlatformType)9999), "a type that is not in the list has no position");
        }

        // ---- Custom mod platform list ----

        private static void CustomPlatformIndexRoundTrip()
        {
            for (int index = 0; index < 3; index++)
            {
                Platform? platform = CustomModRules.PlatformForIndex(index);
                SelfCheckAssert.True(platform.HasValue, "position " + index + " has a platform");
                SelfCheckAssert.Equal(index, CustomModRules.IndexForPlatform(platform.Value), "position " + index + " goes back to itself");
            }
        }

        private static void CustomPlatformRoundTrip()
        {
            Platform[] platforms = { Platform.PS3, Platform.PS4, Platform.XBOX360 };

            foreach (Platform platform in platforms)
            {
                int index = CustomModRules.IndexForPlatform(platform);
                SelfCheckAssert.True(index >= 0, platform + " is in the list");
                SelfCheckAssert.Equal<Platform?>(platform, CustomModRules.PlatformForIndex(index), platform + " goes back to itself");
            }
        }

        private static void CustomPlatformOutside()
        {
            SelfCheckAssert.Equal<Platform?>(null, CustomModRules.PlatformForIndex(3), "position 3 is not listed");
            SelfCheckAssert.Equal<Platform?>(null, CustomModRules.PlatformForIndex(-1), "position -1 is not listed");
            SelfCheckAssert.Equal(-1, CustomModRules.IndexForPlatform((Platform)9999), "a platform that is not in the list has no position");
        }

        // ---- PS4 USB archive clean-up guard (edge cases) ----

        private static void Ps4ArchiveInside()
        {
            // The archive is one plain file name inside the downloads folder: allowed.
            SelfCheckAssert.True(Ps4UsbCopyRules.CanDeleteArchiveFile("/srv/ArisenDownloads", "/srv/ArisenDownloads/app.zip", "/srv/ArisenDownloads/app.zip"), "the recorded archive directly in the downloads folder is allowed");
            SelfCheckAssert.True(Ps4UsbCopyRules.CanDeleteArchiveFile("/srv/ArisenDownloads/", "/srv/ArisenDownloads/app.zip", "/srv/ArisenDownloads/app.zip"), "a trailing separator on the downloads folder does not change the answer");
            SelfCheckAssert.True(Ps4UsbCopyRules.CanDeleteArchiveFile("/srv/ArisenDownloads", "/srv/ArisenDownloads/Apps/app.zip", "/srv/ArisenDownloads/Apps/app.zip"), "the recorded archive in a subfolder is allowed when it is exactly the recorded path");
            SelfCheckAssert.True(!Ps4UsbCopyRules.CanDeleteArchiveFile("/srv/ArisenDownloads", "/srv/ArisenDownloads/Apps/other.zip", "/srv/ArisenDownloads/Apps/app.zip"), "another file in a subfolder is refused, even inside the downloads folder");
            SelfCheckAssert.True(!Ps4UsbCopyRules.CanDeleteArchiveFile("/srv/ArisenDownloads", "/srv/ArisenDownloads/app.zip", string.Empty), "no recorded path refuses");
        }

        private static void Ps4SiblingPrefix()
        {
            // "/srv/ArisenDownloads2" starts with the same text but is a different folder.
            SelfCheckAssert.True(!Ps4UsbCopyRules.CanDeleteArchiveFile("/srv/ArisenDownloads", "/srv/ArisenDownloads2/app.zip", "/srv/ArisenDownloads2/app.zip"), "an archive in a sibling folder with the same prefix is refused");
            SelfCheckAssert.True(!Ps4UsbCopyRules.CanDeleteDownloadFolder("/srv/ArisenDownloads", "/srv/ArisenDownloads2/app"), "a folder in a sibling folder with the same prefix is refused");
        }

        private static void Ps4NullInputs()
        {
            SelfCheckAssert.True(!Ps4UsbCopyRules.CanDeleteArchiveFile(null, "/srv/ArisenDownloads/app.zip", "/srv/ArisenDownloads/app.zip"), "a null downloads folder refuses");
            SelfCheckAssert.True(!Ps4UsbCopyRules.CanDeleteArchiveFile("/srv/ArisenDownloads", null, "/srv/ArisenDownloads/app.zip"), "a null archive path refuses");
            SelfCheckAssert.True(!Ps4UsbCopyRules.CanDeleteDownloadFolder(null, "/srv/ArisenDownloads/app"), "a null downloads folder refuses a folder");
            SelfCheckAssert.True(!Ps4UsbCopyRules.CanDeleteDownloadFolder("/srv/ArisenDownloads", null), "a null folder refuses");
        }

        private static void Ps4FolderRefusals()
        {
            // The downloads folder itself, a sibling with the same prefix and the root are never deleted.
            SelfCheckAssert.True(!Ps4UsbCopyRules.CanDeleteDownloadFolder("/srv/ArisenDownloads", "/srv/ArisenDownloads"), "the downloads folder is not deleted");
            SelfCheckAssert.True(!Ps4UsbCopyRules.CanDeleteDownloadFolder("/srv/ArisenDownloads", "/srv/ArisenDownloads2"), "a sibling folder with the same prefix is not deleted");
            SelfCheckAssert.True(!Ps4UsbCopyRules.CanDeleteDownloadFolder("/srv/ArisenDownloads", "/"), "the file system root is not deleted");
        }

        // ---- webMAN games listing parser (edge cases) ----

        private static void GamesUppercase()
        {
            List<WebManGameEntry> games = WebManGamesPage.Parse("<a href=\"/MOUNT.PS3/dev_hdd0/X\">X</a>", Console);

            SelfCheckAssert.Equal(1, games.Count, "an upper-case mount command is a game");
            SelfCheckAssert.Equal("http://" + Console + "/MOUNT.PS3/dev_hdd0/X", games[0].Url, "the path is kept as written");
        }

        private static void GamesCaseDuplicate()
        {
            List<WebManGameEntry> games = WebManGamesPage.Parse("<a href=\"/mount.ps3/A\">A</a><a href=\"/MOUNT.PS3/A\">A again</a>", Console);

            SelfCheckAssert.Equal(1, games.Count, "two links that differ only in case are one game");
            SelfCheckAssert.Equal("A", games[0].Title, "the first one on the page is kept");
        }

        private static void GamesSameHostPort()
        {
            List<WebManGameEntry> games = WebManGamesPage.Parse("<a href=\"http://" + Console + ":8080/mount.ps3/x\">X</a>", Console + ":8080");

            SelfCheckAssert.Equal(1, games.Count, "an absolute link to the same host with the console port is a game");
            SelfCheckAssert.Equal("http://" + Console + ":8080/mount.ps3/x", games[0].Url, "the console port is kept in the address");
        }

        private static void GamesTitleAttribute()
        {
            List<WebManGameEntry> games = WebManGamesPage.Parse("<a href=\"/mount.ps3/x\" title=\"Named Game\"></a>", Console);

            SelfCheckAssert.Equal(1, games.Count, "a link with no text is still a game");
            SelfCheckAssert.Equal("Named Game", games[0].Title, "the title attribute is the title when the text is empty");
        }

        private static void GamesPathTitle()
        {
            List<WebManGameEntry> games = WebManGamesPage.Parse("<a href=\"/mount.ps3/dev_hdd0/GAMES/BLUS%2030001\">  </a>", Console);

            SelfCheckAssert.Equal(1, games.Count, "a link with only spaces as text is still a game");
            SelfCheckAssert.Equal("BLUS 30001", games[0].Title, "the last path segment, decoded, is the title when there is no text or title attribute");
        }

        private static void GamesNoHref()
        {
            List<WebManGameEntry> games = WebManGamesPage.Parse("<a name=\"top\">Top</a><a href=\"/mount.ps3/x\">X</a>", Console);

            SelfCheckAssert.Equal(1, games.Count, "an anchor with no href is skipped");
            SelfCheckAssert.Equal("X", games[0].Title, "the anchor with the href is the game");
        }

        private static void GamesNullConsole()
        {
            const string page = "<a href=\"/mount.ps3/x\">X</a>";

            SelfCheckAssert.Equal(0, WebManGamesPage.Parse(page, null).Count, "no console address gives no games");
            SelfCheckAssert.Equal(0, WebManGamesPage.Parse(page, string.Empty).Count, "an empty console address gives no games");
        }

        private static void GamesTrailingSlash()
        {
            string url;
            SelfCheckAssert.True(WebManGamesPage.TryResolveMountUrl(Console + "/", "/mount.ps3/x", out url), "a console address with a trailing slash resolves");
            SelfCheckAssert.Equal("http://" + Console + "/mount.ps3/x", url, "the address has no doubled slash");
        }

        private static void GamesLineBreak()
        {
            string url;
            SelfCheckAssert.True(!WebManGamesPage.TryResolveMountUrl(Console, "/mount.ps3/a\nb", out url), "a link with a line break is refused");
            SelfCheckAssert.True(url == null, "no address is given for a refused link");
        }

        private static void GamesNoConsoleResolve()
        {
            string url;
            SelfCheckAssert.True(!WebManGamesPage.TryResolveMountUrl(null, "/mount.ps3/x", out url), "no console address refuses the resolve");
        }

        // ---- Package read guard: null Name / ContentId / Rap (pure, plain strings; no old-tree type) ----

        private static void PackageReadNameAndContentId()
        {
            Func<string, string, bool> rule = ArisenStudio.Services.Extra.NameRefusalRules.PackageReadRules.HasNameAndContentId;
            SelfCheckAssert.True(!rule(null, "CONTENT01"), "a null name is refused");
            SelfCheckAssert.True(!rule("Game", null), "a null content id is refused");
            SelfCheckAssert.True(!rule("   ", "CONTENT01"), "a blank name is refused");
            SelfCheckAssert.True(!rule("Game", ""), "an empty content id is refused");
            SelfCheckAssert.True(rule("Game", "CONTENT01"), "a name and a content id together are accepted");
        }

        private static void PackageReadNameOnly()
        {
            Func<string, bool> rule = ArisenStudio.Services.Extra.NameRefusalRules.PackageReadRules.HasName;
            SelfCheckAssert.True(!rule(null), "a null name is refused for uninstall");
            SelfCheckAssert.True(!rule(""), "an empty name is refused for uninstall");
            SelfCheckAssert.True(rule("Game"), "a name is accepted for uninstall");
        }

        private static void PackageReadIncludeRap()
        {
            var include = new Func<string, string, bool>(ArisenStudio.Services.Extra.NameRefusalRules.PackageReadRules.IncludeRap);
            const string url = "https://example.invalid/package.pkg";
            SelfCheckAssert.True(!include(null, url), "a null RAP is not required (no crash)");
            SelfCheckAssert.True(!include("", url), "an empty RAP is missing, so it is not included");
            SelfCheckAssert.True(!include("MISSING", url), "a MISSING RAP is not included");
            SelfCheckAssert.True(!include("NOT REQUIRED", null), "NOT REQUIRED with no package URL is not included");
            SelfCheckAssert.True(include("NOT REQUIRED", url), "NOT REQUIRED with a package URL is still included (old IsRapRequired)");
            SelfCheckAssert.True(include("0123456789ABCDEF0123456789ABCDEF", url), "a real RAP value is included");
        }

        // ---- DEV-xbox-serial-validation: when the invalid-serial box may show (pure; compiled XboxHDKey.cs) ----

        private static void XboxSerialBoxConsole()
        {
            var rule = new Func<string, bool>(ArisenStudio.Forms.Tools.XBOX.XboxHDKey.ShouldShowConsoleSerialBox);
            SelfCheckAssert.True(!rule(null), "no text: no box");
            SelfCheckAssert.True(!rule(string.Empty), "empty text: no box");
            SelfCheckAssert.True(rule("12345678901"), "11 digits (incomplete) with text: box");
            SelfCheckAssert.True(rule("1234567890123"), "13 digits (too long) with text: box");
            SelfCheckAssert.True(rule("12345678901A"), "12 characters with a letter: box");
            SelfCheckAssert.True(!rule("123456789012"), "12 digits: valid, no box");
        }

        private static void XboxSerialBoxMotherboard()
        {
            var rule = new Func<string, bool>(ArisenStudio.Forms.Tools.XBOX.XboxHDKey.ShouldShowMotherboardSerialBox);
            SelfCheckAssert.True(!rule(null), "no text: no box");
            SelfCheckAssert.True(!rule(string.Empty), "empty text: no box");
            SelfCheckAssert.True(rule("ABCDEF"), "partial hex with text: box");
            SelfCheckAssert.True(rule("0123456789ABCDEG"), "16 characters with G: box");
            SelfCheckAssert.True(!rule("0123456789ABCDEF"), "16 upper-case hex digits: valid, no box");
            SelfCheckAssert.True(!rule("0123456789abcdef"), "16 lower-case hex digits: valid, no box");
        }

        // ---- D-85: blank package names and empty game-save creator names (pure) ----

        private static void NameRefusalBlankPackage()
        {
            SelfCheckAssert.True(ArisenStudio.Services.Extra.NameRefusalRules.IsBlankPackageName(null), "null is blank");
            SelfCheckAssert.True(ArisenStudio.Services.Extra.NameRefusalRules.IsBlankPackageName(string.Empty), "empty is blank");
            SelfCheckAssert.True(ArisenStudio.Services.Extra.NameRefusalRules.IsBlankPackageName("   "), "spaces only is blank");
            SelfCheckAssert.True(ArisenStudio.Services.Extra.NameRefusalRules.IsBlankPackageName("."), "a dot alone is blank");
            SelfCheckAssert.True(ArisenStudio.Services.Extra.NameRefusalRules.IsBlankPackageName(" . . "), "dots and spaces only is blank");
            SelfCheckAssert.True(!ArisenStudio.Services.Extra.NameRefusalRules.IsBlankPackageName("EP0001-NPEB00001_00-APP.pkg"), "a real package name is not blank");
            SelfCheckAssert.True(!ArisenStudio.Services.Extra.NameRefusalRules.IsBlankPackageName(".pkg"), "a name with text after the dot is not blank");
        }

        private static void NameRefusalEmptyCreator()
        {
            SelfCheckAssert.True(ArisenStudio.Services.Extra.NameRefusalRules.IsEmptyCreatorName(null), "no creator is empty");
            SelfCheckAssert.True(ArisenStudio.Services.Extra.NameRefusalRules.IsEmptyCreatorName(" "), "spaces only is empty");
            SelfCheckAssert.True(ArisenStudio.Services.Extra.NameRefusalRules.IsEmptyCreatorName("/ & /"), "only separators is empty");
            SelfCheckAssert.True(!ArisenStudio.Services.Extra.NameRefusalRules.IsEmptyCreatorName("Team Alpha"), "a creator is not empty");
            SelfCheckAssert.True(!ArisenStudio.Services.Extra.NameRefusalRules.IsEmptyCreatorName("/ Team Beta"), "one creator after a separator is not empty");
        }

        // ---- Catalogue load deadline (pure: the clock is passed in; no request is made). Type is in registered DatabaseClient.cs ----

        private static void CatalogueDeadlineIs30Seconds()
        {
            SelfCheckAssert.Equal(30, (int)ArisenStudio.Database.CatalogueDeadline.Limit.TotalSeconds, "the whole catalogue load has a 30 second limit");
        }

        private static void CatalogueDeadlineHasPassedAt30()
        {
            DateTime start = new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);
            SelfCheckAssert.True(!ArisenStudio.Database.CatalogueDeadline.HasPassed(start, start.AddSeconds(29)), "29 seconds is inside the limit");
            SelfCheckAssert.True(ArisenStudio.Database.CatalogueDeadline.HasPassed(start, start.AddSeconds(30)), "exactly 30 seconds has passed the limit");
        }

        private static void CatalogueDeadlineRemainingNeverNegative()
        {
            DateTime start = new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);
            SelfCheckAssert.Equal(TimeSpan.FromSeconds(20), ArisenStudio.Database.CatalogueDeadline.Remaining(start, start.AddSeconds(10)), "10 seconds in leaves 20");
            SelfCheckAssert.Equal(TimeSpan.Zero, ArisenStudio.Database.CatalogueDeadline.Remaining(start, start.AddSeconds(45)), "after the limit nothing is left, never negative");
        }
    }
}
#endif

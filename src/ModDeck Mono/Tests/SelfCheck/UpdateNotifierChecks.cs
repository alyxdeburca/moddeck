#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Runtime.Startup;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Offline checks for the notify-only update check: the version comparison and the update feed parser, both pure.
    /// Canned XML only; no request is made. Expected values were derived by hand from UpdateFeed.cs and UpdateVersion.cs.
    /// Not compiled or run when written (no Mono on the drafting host).
    /// Registration: add <c>UpdateNotifierChecks.AddTo(cases);</c> to SelfCheckRunner.Run after
    /// <c>FakeServerPs3ControlChecks.AddTo(cases);</c>, and add the three Compile lines to the csproj.
    /// </summary>
    internal static class UpdateNotifierChecks
    {
        private const string ValidFeed =
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
            "<item>" +
            "<version>1.2.10</version>" +
            "<url>https://example.invalid/release</url>" +
            "<changelog>Canned text only.</changelog>" +
            "<mandatory>false</mandatory>" +
            "</item>";

        private const string ExternalEntityFeed =
            "<?xml version=\"1.0\"?>" +
            "<!DOCTYPE item [ <!ENTITY ext SYSTEM \"file:///etc/passwd\"> ]>" +
            "<item><version>9.9.9</version><url>&ext;</url></item>";

        private const string InternalEntityFeed =
            "<?xml version=\"1.0\"?>" +
            "<!DOCTYPE item [ <!ENTITY a \"x\"> ]>" +
            "<item><version>9.9.9</version><url>&a;</url></item>";

        public static void AddTo(List<SelfCheckCase> cases)
        {
            // Version comparison
            cases.Add(new SelfCheckCase("Update.Version.OneTwoThreeVsOneTwoTen", VersionOneTwoThreeVsOneTwoTen));
            cases.Add(new SelfCheckCase("Update.Version.Equal", VersionEqual));
            cases.Add(new SelfCheckCase("Update.Version.Older", VersionOlder));
            cases.Add(new SelfCheckCase("Update.Version.Malformed", VersionMalformed));
            cases.Add(new SelfCheckCase("Update.Version.Empty", VersionEmpty));

            // Feed parser
            cases.Add(new SelfCheckCase("Update.Feed.Valid", FeedValid));
            cases.Add(new SelfCheckCase("Update.Feed.DoctypeExternalEntityRefused", FeedDoctypeExternalEntityRefused));
            cases.Add(new SelfCheckCase("Update.Feed.DoctypeInternalEntityRefused", FeedDoctypeInternalEntityRefused));
            cases.Add(new SelfCheckCase("Update.Feed.OversizedRefused", FeedOversizedRefused));
            cases.Add(new SelfCheckCase("Update.Feed.WrongRootRefused", FeedWrongRootRefused));
            cases.Add(new SelfCheckCase("Update.Feed.MissingOrBadVersionRefused", FeedMissingOrBadVersionRefused));
            cases.Add(new SelfCheckCase("Update.Feed.EmptyRefused", FeedEmptyRefused));
            cases.Add(new SelfCheckCase("Update.WhatsNew.ShowOncePerVersion", WhatsNewShowOncePerVersion));
        }

        private static void VersionOneTwoThreeVsOneTwoTen()
        {
            // Text comparison would call "1.2.10" older. Numeric parts must make it newer.
            SelfCheckAssert.Equal(VersionRelation.Newer, UpdateVersion.Compare("1.2.3", "1.2.10"), "running 1.2.3, feed 1.2.10");
            SelfCheckAssert.Equal(VersionRelation.Older, UpdateVersion.Compare("1.2.10", "1.2.3"), "running 1.2.10, feed 1.2.3");
        }

        private static void VersionEqual()
        {
            SelfCheckAssert.Equal(VersionRelation.Same, UpdateVersion.Compare("1.2.3", "1.2.3"), "equal texts");
            SelfCheckAssert.Equal(VersionRelation.Same, UpdateVersion.Compare("1.2.3", "1.2.3.0"), "missing part counts as zero");
            SelfCheckAssert.Equal(VersionRelation.Same, UpdateVersion.Compare("0.1.0.0", "0.1"), "two parts padded to four");
        }

        private static void VersionOlder()
        {
            SelfCheckAssert.Equal(VersionRelation.Older, UpdateVersion.Compare("0.3.3.3", "0.3.3.2"), "feed older than running");
            SelfCheckAssert.Equal(VersionRelation.Newer, UpdateVersion.Compare("0.3.3.3", "0.3.4"), "feed newer in the third part");
        }

        private static void VersionMalformed()
        {
            string[] bad = { "1.2.x", "1.2.3-beta", "v1.2.3", "1", "1.2.3.4.5", " 1.2.3", "1..3", "1.2.3 ", "+1.2", "1000000000.0" };
            foreach (string text in bad)
            {
                SelfCheckAssert.Equal(VersionRelation.Invalid, UpdateVersion.Compare("1.2.3", text), "feed text <" + text + ">");
                SelfCheckAssert.Equal(VersionRelation.Invalid, UpdateVersion.Compare(text, "1.2.3"), "running text <" + text + ">");
            }
        }

        private static void VersionEmpty()
        {
            SelfCheckAssert.Equal(VersionRelation.Invalid, UpdateVersion.Compare("1.2.3", ""), "empty feed version");
            SelfCheckAssert.Equal(VersionRelation.Invalid, UpdateVersion.Compare("1.2.3", null), "null feed version");
            SelfCheckAssert.Equal(VersionRelation.Invalid, UpdateVersion.Compare("", "1.2.3"), "empty running version");
            SelfCheckAssert.Equal(VersionRelation.Invalid, UpdateVersion.Compare(null, null), "both null");
        }

        private static void FeedValid()
        {
            UpdateFeedResult result = UpdateFeed.ParseText(ValidFeed);
            SelfCheckAssert.True(result.Accepted, "valid feed refused: " + result.Error);
            SelfCheckAssert.Equal("1.2.10", result.Version, "feed version");
            SelfCheckAssert.Equal("https://example.invalid/release", result.DownloadUrl, "feed url kept as information");
            SelfCheckAssert.True(!result.Mandatory, "mandatory should be false");
        }

        private static void FeedDoctypeExternalEntityRefused()
        {
            UpdateFeedResult result = UpdateFeed.ParseText(ExternalEntityFeed);
            SelfCheckAssert.True(!result.Accepted, "a DOCTYPE with an external entity was accepted");
            SelfCheckAssert.True(result.Error != null, "refusal has no reason");
            SelfCheckAssert.True(result.Version == null, "no version may be read from a refused feed");
        }

        private static void FeedDoctypeInternalEntityRefused()
        {
            UpdateFeedResult result = UpdateFeed.ParseText(InternalEntityFeed);
            SelfCheckAssert.True(!result.Accepted, "a DOCTYPE with an internal entity was accepted");
        }

        private static void FeedOversizedRefused()
        {
            // Text limit: the valid feed is longer than 16 characters, so it is refused before parsing.
            UpdateFeedResult text = UpdateFeed.ParseText(ValidFeed, 16);
            SelfCheckAssert.True(!text.Accepted, "text over the limit was accepted");

            // Byte limit: one byte over MaxFeedBytes.
            UpdateFeedResult bytes = UpdateFeed.ParseBytes(new byte[UpdateFeed.MaxFeedBytes + 1]);
            SelfCheckAssert.True(!bytes.Accepted, "body over the byte limit was accepted");
        }

        private static void FeedWrongRootRefused()
        {
            UpdateFeedResult result = UpdateFeed.ParseText("<other><version>9.9.9</version></other>");
            SelfCheckAssert.True(!result.Accepted, "root other than item was accepted");
        }

        private static void FeedMissingOrBadVersionRefused()
        {
            SelfCheckAssert.True(!UpdateFeed.ParseText("<item><url>https://example.invalid/x</url></item>").Accepted, "missing version was accepted");
            SelfCheckAssert.True(!UpdateFeed.ParseText("<item><version>abc</version></item>").Accepted, "non-numeric version was accepted");
            SelfCheckAssert.True(!UpdateFeed.ParseText("<item><version>1.2.3-beta</version></item>").Accepted, "suffixed version was accepted");
        }

        private static void WhatsNewShowOncePerVersion()
        {
            SelfCheckAssert.True(WhatsNewPolicy.ShouldShowForVersion(null, "1.0.0.0"), "first run should show");
            SelfCheckAssert.True(!WhatsNewPolicy.ShouldShowForVersion("1.0.0.0", "1.0.0.0"), "the same version should not show again");
            SelfCheckAssert.True(WhatsNewPolicy.ShouldShowForVersion("1.0.0.0", "1.0.1.0"), "a new version should show");
            SelfCheckAssert.True(!WhatsNewPolicy.ShouldShowForVersion("1.0.0.0", ""), "an empty current version should not show");
        }

        private static void FeedEmptyRefused()
        {
            SelfCheckAssert.True(!UpdateFeed.ParseText("").Accepted, "empty text was accepted");
            SelfCheckAssert.True(!UpdateFeed.ParseText(null).Accepted, "null text was accepted");
            SelfCheckAssert.True(!UpdateFeed.ParseBytes(new byte[0]).Accepted, "empty body was accepted");
        }
    }
}
#endif

#if SELFCHECK
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Serialization;
using ArisenStudio.Models.GameData.PS3;
using ArisenStudio.Forms.Dashboard;
using ArisenStudio.Services;
using ArisenStudio.Services.Adapters;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Offline checks for the hardened title-patch parse (GameUpdateParser.TryParse) and the shared reader settings
    /// (HardenedXmlSettings). Nothing is downloaded: every text is canned. The reference result comes from the same
    /// XmlSerializer.Deserialize(TextReader) call that the old production code made, so the two results can be compared field by field.
    /// Registration: add <c>HardenedXmlChecks.AddTo(cases);</c> to SelfCheckRunner.Run after IntegrationChecks.AddTo,
    /// and add <c>Tests\SelfCheck\HardenedXmlChecks.cs</c> to the csproj.
    /// </summary>
    internal static class HardenedXmlChecks
    {
        private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>";

        // A valid title patch on one line, as the server sends it.
        private const string Sample =
            Declaration +
            "<titlepatch titleid=\"BLES00000\" status=\"alive\">" +
            "<tag name=\"BLES00000\" popup=\"false\" signoff=\"false\">" +
            "<package version=\"01.00\" size=\"1000\" sha1sum=\"aa\" url=\"http://a.example/dl/UP0001-BLES00000_00-A.pkg\" ps3_system_ver=\"03.4000\">" +
            "<paramsfo><TITLE>Old Game (Update)</TITLE></paramsfo></package>" +
            "<package version=\"01.02\" size=\"2048\" sha1sum=\"bb\" url=\"http://a.example/dl/UP0001-BLES00000_00-B.pkg?x=1\" ps3_system_ver=\"04.8800\">" +
            "<paramsfo><TITLE>My Game (Demo)</TITLE></paramsfo></package>" +
            "</tag></titlepatch>";

        // The same content pretty-printed, with whitespace between the elements.
        private const string PrettySample =
            Declaration + "\r\n" +
            "<titlepatch titleid=\"BLES00000\" status=\"alive\">\r\n" +
            "  <tag name=\"BLES00000\" popup=\"false\" signoff=\"false\">\r\n" +
            "    <package version=\"01.02\" size=\"2048\" sha1sum=\"bb\" url=\"http://a.example/dl/UP0001-BLES00000_00-B.pkg?x=1\" ps3_system_ver=\"04.8800\">\r\n" +
            "      <paramsfo><TITLE>My Game (Demo)</TITLE></paramsfo>\r\n" +
            "    </package>\r\n" +
            "  </tag>\r\n" +
            "</titlepatch>\r\n";

        // A DOCTYPE with an external entity. The path points nowhere, so a resolver that fetched it would only fail.
        private const string DoctypeSample =
            "<?xml version=\"1.0\"?>" +
            "<!DOCTYPE titlepatch [ <!ENTITY ext SYSTEM \"file:///nonexistent-arisen-selfcheck/secret.xml\"> ]>" +
            "<titlepatch titleid=\"&ext;\" status=\"alive\"/>";

        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("HardenedXml.Factory.Settings", FactorySettings));
            cases.Add(new SelfCheckCase("HardenedXml.Factory.SmallLimitRefusesSample", FactorySmallLimit));
            cases.Add(new SelfCheckCase("HardenedXml.TitlePatch.MatchesXmlSerializer", TitlePatchMatches));
            cases.Add(new SelfCheckCase("HardenedXml.TitlePatch.PrettyPrintedMatches", TitlePatchPrettyPrintedMatches));
            cases.Add(new SelfCheckCase("HardenedXml.TitlePatch.DoctypeRefused", TitlePatchDoctypeRefused));
            cases.Add(new SelfCheckCase("HardenedXml.TitlePatch.OversizeRefused", TitlePatchOversizeRefused));
            cases.Add(new SelfCheckCase("HardenedXml.News.DoctypeRefused", NewsDoctypeRefused));
            cases.Add(new SelfCheckCase("HardenedXml.News.MissingDateIsNoDate", NewsMissingDateIsNoDate));
            cases.Add(new SelfCheckCase("HardenedXml.News.OversizeRefused", NewsOversizeRefused));
        }

        // The old production call, kept only as the reference for the comparison. Same overload, same text.
        private static TitlePatch LegacyParse(string text)
        {
            XmlSerializer serializer = new XmlSerializer(typeof(TitlePatch));
            using (TextReader reader = new StringReader(text))
            {
                return (TitlePatch)serializer.Deserialize(reader);
            }
        }

        // XmlReaderSettings.XmlResolver is write-only in .NET Framework, so the value is read from its backing field.
        // When that field is not found the check fails; it does not pass without looking.
        private static bool ResolverIsNull(XmlReaderSettings settings)
        {
            FieldInfo field = typeof(XmlReaderSettings).GetField("xmlResolver", BindingFlags.NonPublic | BindingFlags.Instance);
            SelfCheckAssert.NotNull(field, "XmlReaderSettings backing field for XmlResolver (name not found)");
            return field.GetValue(settings) == null;
        }

        // Reads the whole text with the settings. Returns the XmlException message, or null when the text was read.
        private static string ReadAllError(string text, XmlReaderSettings settings)
        {
            try
            {
                using (XmlReader reader = XmlReader.Create(new StringReader(text), settings))
                {
                    while (reader.Read())
                    {
                    }
                }
                return null;
            }
            catch (XmlException ex)
            {
                return ex.Message;
            }
        }

        private static void FactorySettings()
        {
            XmlReaderSettings settings = HardenedXmlSettings.Create(1000);
            SelfCheckAssert.True(settings.DtdProcessing == DtdProcessing.Prohibit, "DtdProcessing should be Prohibit");
            SelfCheckAssert.Equal(1000L, settings.MaxCharactersInDocument, "MaxCharactersInDocument");
            SelfCheckAssert.Equal(1000L, settings.MaxCharactersFromEntities, "MaxCharactersFromEntities");
            SelfCheckAssert.True(ResolverIsNull(settings), "XmlResolver should be null");

            bool threw = false;
            try
            {
                HardenedXmlSettings.Create(0);
            }
            catch (ArgumentOutOfRangeException)
            {
                threw = true;
            }
            SelfCheckAssert.True(threw, "Create(0) should throw ArgumentOutOfRangeException");
        }

        private static void FactorySmallLimit()
        {
            string error = ReadAllError(Sample, HardenedXmlSettings.Create(64));
            SelfCheckAssert.NotNull(error, "a 64-character limit should refuse the sample");
        }

        private static void TitlePatchMatches()
        {
            TitlePatch legacy = LegacyParse(Sample);
            TitlePatch hardened = GameUpdateParser.TryParse(Sample);
            AssertSamePatch(legacy, hardened, "sample");

            SelfCheckAssert.Equal(GameUpdateParser.GetCleanTitle(legacy), GameUpdateParser.GetCleanTitle(hardened), "GetCleanTitle");
            AssertSameRows(GameUpdateParser.ToRows(legacy, null), GameUpdateParser.ToRows(hardened, null), "ToRows");
        }

        private static void TitlePatchPrettyPrintedMatches()
        {
            AssertSamePatch(LegacyParse(PrettySample), GameUpdateParser.TryParse(PrettySample), "pretty-printed sample");
        }

        private static void TitlePatchDoctypeRefused()
        {
            SelfCheckAssert.True(GameUpdateParser.TryParse(DoctypeSample) == null, "a document with a DOCTYPE should give null");

            // The same refusal seen at the reader: the DOCTYPE is rejected before any entity is looked up.
            XmlReaderSettings settings = HardenedXmlSettings.Create(HardenedXmlSettings.TitlePatchMaxCharacters);
            string message = ReadAllError(DoctypeSample, settings);
            SelfCheckAssert.NotNull(message, "XmlReader should refuse a DOCTYPE");
            SelfCheckAssert.True(ResolverIsNull(settings), "no resolver, so the external entity cannot be fetched");
        }

        private static void TitlePatchOversizeRefused()
        {
            long limit = HardenedXmlSettings.TitlePatchMaxCharacters;

            // Split the sample after its declaration, so a comment can be put in front of the root element.
            string body = Sample.Substring(Declaration.Length);
            string small = Declaration + "<!--x-->" + body;
            string oversize = Declaration + "<!--" + new string('a', (int)limit) + "-->" + body;

            SelfCheckAssert.True(oversize.Length > limit, "the test document must be over the limit");
            SelfCheckAssert.True(GameUpdateParser.TryParse(small) != null, "a small document should parse");
            SelfCheckAssert.True(GameUpdateParser.TryParse(oversize) == null, "a document over the limit should give null");
        }

        private const string NewsDoctypeFeed =
            "<?xml version=\"1.0\"?>" +
            "<!DOCTYPE rss [ <!ENTITY ext SYSTEM \"file:///nonexistent-arisen-selfcheck/news\"> ]>" +
            "<rss><channel><item><title>&ext;</title></item></channel></rss>";

        private const string NewsNoDateFeed =
            "<?xml version=\"1.0\"?><rss><channel><item><title>Title</title><description>Text</description></item></channel></rss>";

        // A news feed with a DOCTYPE is refused by the parser (no entity is fetched), so the load fails cleanly.
        private static void NewsDoctypeRefused()
        {
            bool threw = false;
            try
            {
                NewsFeedLoader.Parse(new MemoryStream(Encoding.UTF8.GetBytes(NewsDoctypeFeed)));
            }
            catch (XmlException)
            {
                threw = true;
            }

            SelfCheckAssert.True(threw, "a news feed with a DOCTYPE should be refused");
        }

        // A missing pubDate gives "no date" (DateTime.MinValue), not an exception and not a made-up date.
        private static void NewsMissingDateIsNoDate()
        {
            List<NewsEntry> entries = NewsFeedLoader.Parse(new MemoryStream(Encoding.UTF8.GetBytes(NewsNoDateFeed)));
            SelfCheckAssert.Equal(1, entries.Count, "news entry count");
            SelfCheckAssert.True(entries[0].Published == DateTime.MinValue, "a missing pubDate should give no date (DateTime.MinValue)");
        }

        // A declared body over 5 MB is refused before it is read. No network: the content is an in-memory array.
        private static void NewsOversizeRefused()
        {
            using (HttpResponseMessage response = new HttpResponseMessage { Content = new ByteArrayContent(new byte[NewsFeedLoader.MaxNewsBytes + 1]) })
            {
                bool threw = false;
                try
                {
                    NewsFeedLoader.ReadCappedAsync(response).GetAwaiter().GetResult();
                }
                catch (InvalidDataException)
                {
                    threw = true;
                }

                SelfCheckAssert.True(threw, "a news body over 5 MB should be refused");
            }
        }

        private static void AssertSamePatch(TitlePatch expected, TitlePatch actual, string what)
        {
            SelfCheckAssert.NotNull(expected, what + ": legacy result");
            SelfCheckAssert.NotNull(actual, what + ": hardened result");
            SelfCheckAssert.Equal(expected.Status, actual.Status, what + ": titlepatch status");
            SelfCheckAssert.Equal(expected.Titleid, actual.Titleid, what + ": titlepatch titleid");

            SelfCheckAssert.True((expected.Tag == null) == (actual.Tag == null), what + ": tag null-ness");
            if (expected.Tag == null)
            {
                return;
            }

            SelfCheckAssert.Equal(expected.Tag.Name, actual.Tag.Name, what + ": tag name");
            SelfCheckAssert.Equal(expected.Tag.Popup, actual.Tag.Popup, what + ": tag popup");
            SelfCheckAssert.Equal(expected.Tag.Signoff, actual.Tag.Signoff, what + ": tag signoff");

            SelfCheckAssert.True((expected.Tag.Package == null) == (actual.Tag.Package == null), what + ": package list null-ness");
            if (expected.Tag.Package == null)
            {
                return;
            }

            SelfCheckAssert.Equal(expected.Tag.Package.Count, actual.Tag.Package.Count, what + ": package count");
            for (int i = 0; i < expected.Tag.Package.Count; i++)
            {
                AssertSamePackage(expected.Tag.Package[i], actual.Tag.Package[i], what + ": package " + i);
            }
        }

        private static void AssertSamePackage(Package expected, Package actual, string what)
        {
            SelfCheckAssert.True((expected == null) == (actual == null), what + ": null-ness");
            if (expected == null)
            {
                return;
            }

            SelfCheckAssert.Equal(expected.Version, actual.Version, what + ": version");
            SelfCheckAssert.Equal(expected.Size, actual.Size, what + ": size");
            SelfCheckAssert.Equal(expected.Sha1Sum, actual.Sha1Sum, what + ": sha1sum");
            SelfCheckAssert.Equal(expected.Url, actual.Url, what + ": url");
            SelfCheckAssert.Equal(expected.Ps3SystemVer, actual.Ps3SystemVer, what + ": ps3_system_ver");

            SelfCheckAssert.True((expected.Paramsfo == null) == (actual.Paramsfo == null), what + ": paramsfo null-ness");
            if (expected.Paramsfo != null)
            {
                SelfCheckAssert.Equal(expected.Paramsfo.Title, actual.Paramsfo.Title, what + ": TITLE");
            }
        }

        private static void AssertSameRows(List<GameUpdateRow> expected, List<GameUpdateRow> actual, string what)
        {
            SelfCheckAssert.Equal(expected.Count, actual.Count, what + ": row count");
            for (int i = 0; i < expected.Count; i++)
            {
                SelfCheckAssert.Equal(expected[i].Url, actual[i].Url, what + ": row " + i + " url");
                SelfCheckAssert.Equal(expected[i].Sha1, actual[i].Sha1, what + ": row " + i + " sha1");
                SelfCheckAssert.Equal(expected[i].FileName, actual[i].FileName, what + ": row " + i + " file name");
                SelfCheckAssert.Equal(expected[i].Version, actual[i].Version, what + ": row " + i + " version");
                SelfCheckAssert.Equal(expected[i].Size, actual[i].Size, what + ": row " + i + " size");
                SelfCheckAssert.Equal(expected[i].MinFirmware, actual[i].MinFirmware, what + ": row " + i + " min firmware");
            }
        }
    }
}
#endif

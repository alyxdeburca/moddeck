#if SELFCHECK
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ArisenStudio.Localization;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Saved-language checks: the catalog names and codes, the resx reader on canned XML, the start-up install and its
    /// English fallbacks, the Settings-page switch, and the embedded en_US resource. The canned text is in memory; no
    /// user file is read or written. Each check leaves <see cref="ResourceText"/> with an empty dictionary.
    /// Not compiled or run when written. Registration: SelfCheckRunner.Run calls <c>LanguageChecks.AddTo(cases);</c>.
    /// </summary>
    internal static class LanguageChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("Language.Catalog.DisplayNames", CatalogDisplayNames));
            cases.Add(new SelfCheckCase("Language.Catalog.CultureForSavedValue", CatalogCultureForSavedValue));
            cases.Add(new SelfCheckCase("Language.Reader.CannedResx", ReaderCannedResx));
            cases.Add(new SelfCheckCase("Language.Reader.BrokenXmlIsEmpty", ReaderBrokenXml));
            cases.Add(new SelfCheckCase("Language.Startup.OverlayCultureOnEnglish", StartupOverlay));
            cases.Add(new SelfCheckCase("Language.Startup.MissingCultureFallsBackToEnglish", StartupMissingCulture));
            cases.Add(new SelfCheckCase("Language.Startup.MissingEnglishFallsBackToCaller", StartupMissingEnglish));
            cases.Add(new SelfCheckCase("Language.Startup.OpenThrowsIsReported", StartupOpenThrows));
            cases.Add(new SelfCheckCase("Language.Startup.ShouldApplyGate", StartupGate));
            cases.Add(new SelfCheckCase("Language.Switch.UnsupportedKeepsPrevious", SwitchUnsupported));
            cases.Add(new SelfCheckCase("Language.Switch.MissingFileKeepsPrevious", SwitchMissingFile));
            cases.Add(new SelfCheckCase("Language.Embedded.EnUsPresent", EmbeddedEnUsPresent));
            cases.Add(new SelfCheckCase("Language.OfflineBox.EnglishFallbackMatchesEnUs", OfflineBoxFallback));
        }

        // ---- canned input ----

        // Builds a minimal .resx document from name/value pairs.
        private static string Resx(params string[] nameValue)
        {
            StringBuilder text = new StringBuilder();
            text.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<root>\n");
            text.Append("  <resheader name=\"resmimetype\"><value>text/microsoft-resx</value></resheader>\n");
            for (int i = 0; i + 1 < nameValue.Length; i += 2)
            {
                text.Append("  <data name=\"" + nameValue[i] + "\" xml:space=\"preserve\"><value>" + nameValue[i + 1] + "</value></data>\n");
            }

            text.Append("</root>");
            return text.ToString();
        }

        private static Stream Bytes(string text)
        {
            return new MemoryStream(Encoding.UTF8.GetBytes(text));
        }

        // Canned files by culture; a culture with no entry gives a null stream (the file is missing).
        private static Func<string, Stream> Files(Dictionary<string, string> xmlByCulture)
        {
            return delegate (string culture)
            {
                string xml;
                return xmlByCulture.TryGetValue(culture, out xml) ? Bytes(xml) : null;
            };
        }

        private static Dictionary<string, string> CannedEnUsAndEs()
        {
            Dictionary<string, string> files = new Dictionary<string, string>(StringComparer.Ordinal);
            files["en_US"] = Resx("GREETING", "Hello", "ONLY_EN", "English only", "SAVE", "Save");
            files["es_ES"] = Resx("GREETING", "Hola", "SAVE", "Guardar");
            return files;
        }

        private static void Clear()
        {
            ResourceText.SetDictionary(null);
        }

        // ---- catalog ----

        private static void CatalogDisplayNames()
        {
            string[] expected = { "English", "Espa\u00f1ol", "Portugu\u00eas (Brasil)", "Rom\u00e2n\u0103", "Svenska", "T\u00fcrk\u00e7e" };
            IList<string> names = LanguageCatalog.DisplayNames;
            SelfCheckAssert.Equal(expected.Length, names.Count, "display name count");
            for (int i = 0; i < expected.Length; i++)
            {
                SelfCheckAssert.Equal(expected[i], names[i], "display name " + i);
            }

            SelfCheckAssert.Equal("en_US", LanguageCatalog.CultureForName("English"), "English culture");
            SelfCheckAssert.Equal("tr_TR", LanguageCatalog.CultureForName("T\u00fcrk\u00e7e"), "Turkish culture");
            SelfCheckAssert.True(LanguageCatalog.CultureForName("Klingon") == null, "unknown name has no culture");
            SelfCheckAssert.True(LanguageCatalog.CultureForName("es_ES") == null, "a resx code is not a display name");
        }

        private static void CatalogCultureForSavedValue()
        {
            SelfCheckAssert.Equal("es_ES", LanguageCatalog.CultureFor("Espa\u00f1ol"), "Spanish saved name");
            SelfCheckAssert.Equal("pt_BR", LanguageCatalog.CultureFor("Portugu\u00eas (Brasil)"), "Portuguese saved name");
            SelfCheckAssert.Equal("ro_RO", LanguageCatalog.CultureFor("Rom\u00e2n\u0103"), "Romanian saved name");
            SelfCheckAssert.Equal("sv_SE", LanguageCatalog.CultureFor("Svenska"), "Swedish saved name");
            SelfCheckAssert.Equal("en_US", LanguageCatalog.CultureFor("English"), "English saved name");
            SelfCheckAssert.Equal("en_US", LanguageCatalog.CultureFor(null), "null saved value is English");
            SelfCheckAssert.Equal("en_US", LanguageCatalog.CultureFor(""), "empty saved value is English");
            SelfCheckAssert.Equal("en_US", LanguageCatalog.CultureFor("Klingon"), "unknown saved value is English");
            SelfCheckAssert.Equal("es_ES", LanguageCatalog.CultureFor("es-ES"), "resx code with a hyphen");
            SelfCheckAssert.Equal("tr_TR", LanguageCatalog.CultureFor("tr"), "bare language code");
            SelfCheckAssert.Equal("Svenska", LanguageCatalog.NameForCulture("sv_SE"), "culture back to name");
        }

        // ---- reader ----

        private static void ReaderCannedResx()
        {
            string xml = Resx("A", "Alpha", "B", "Beta and more");
            string problem;
            IReadOnlyDictionary<string, string> values = ResxLanguageLoader.LoadStream(Bytes(xml), out problem);
            SelfCheckAssert.True(problem == null, "canned resx reads without a problem");
            SelfCheckAssert.Equal(2, values.Count, "string entries read");
            SelfCheckAssert.Equal("Alpha", values["A"], "entry A");
        }

        private static void ReaderBrokenXml()
        {
            string problem;
            IReadOnlyDictionary<string, string> values = ResxLanguageLoader.LoadStream(Bytes("<root><data name=\"A\""), out problem);
            SelfCheckAssert.NotNull(problem, "broken XML reports a problem");
            SelfCheckAssert.Equal(0, values.Count, "broken XML gives no entries");

            // Typed, empty and duplicate entries: typed and empty are skipped, the last duplicate wins.
            string mixed = "<root>"
                + "<data name=\"A\"><value>Alpha</value></data>"
                + "<data name=\"ICON\" type=\"System.Drawing.Bitmap, System.Drawing\"><value>xx</value></data>"
                + "<data name=\"EMPTY\"><value></value></data>"
                + "<data name=\"A\"><value>Again</value></data>"
                + "<metadata name=\"M\"><value>ignored</value></metadata>"
                + "</root>";
            values = ResxLanguageLoader.LoadStream(Bytes(mixed), out problem);
            SelfCheckAssert.True(problem == null, "mixed resx reads without a problem");
            SelfCheckAssert.Equal(1, values.Count, "only the string entry with a value is kept");
            SelfCheckAssert.Equal("Again", values["A"], "last duplicate wins");
        }

        // ---- start-up install ----

        private static void StartupOverlay()
        {
            try
            {
                LanguageLoadResult result = LanguageStartup.Install("es_ES", true, Files(CannedEnUsAndEs()), null);
                SelfCheckAssert.True(result.RequestedLoaded, "es_ES loaded");
                SelfCheckAssert.True(result.Installed, "dictionary installed");
                SelfCheckAssert.Equal(0, result.Problems.Count, "no problems");
                SelfCheckAssert.Equal("Hola", ResourceText.Get("GREETING", "Hello (fallback)"), "Spanish text wins");
                SelfCheckAssert.Equal("English only", ResourceText.Get("ONLY_EN", "fallback"), "en_US fills a key es_ES lacks");
                SelfCheckAssert.Equal("Guardar", ResourceText.Get("SAVE", "Save"), "Spanish SAVE");
                SelfCheckAssert.Equal("fallback", ResourceText.Get("NOT_IN_ANY_FILE", "fallback"), "key in no file keeps the caller's English");
            }
            finally
            {
                Clear();
            }
        }

        private static void StartupMissingCulture()
        {
            try
            {
                Dictionary<string, string> files = new Dictionary<string, string>(StringComparer.Ordinal);
                files["en_US"] = Resx("GREETING", "Hello", "SAVE", "Save");
                LanguageLoadResult result = LanguageStartup.Install("pt_BR", true, Files(files), null);
                SelfCheckAssert.True(!result.RequestedLoaded, "pt_BR not loaded");
                SelfCheckAssert.True(result.Installed, "English still installed");
                SelfCheckAssert.True(result.Problems.Count > 0, "missing pt_BR is reported");
                SelfCheckAssert.Equal("Hello", ResourceText.Get("GREETING", "fallback"), "English text after the fallback");
            }
            finally
            {
                Clear();
            }
        }

        private static void StartupMissingEnglish()
        {
            try
            {
                LanguageLoadResult result = LanguageStartup.Install("es_ES", true, Files(new Dictionary<string, string>(StringComparer.Ordinal)), null);
                SelfCheckAssert.True(!result.RequestedLoaded, "es_ES not loaded");
                SelfCheckAssert.True(result.Problems.Count >= 2, "both missing files are reported");
                SelfCheckAssert.Equal("Hello (caller)", ResourceText.Get("GREETING", "Hello (caller)"), "nothing installed: the caller's English is used");
                SelfCheckAssert.Equal(0, result.EntryCount, "no entries installed");
            }
            finally
            {
                Clear();
            }
        }

        private static void StartupOpenThrows()
        {
            try
            {
                Func<string, Stream> throwing = delegate { throw new IOException("canned read failure"); };
                LanguageLoadResult result = LanguageStartup.Install("es_ES", true, throwing, null);
                SelfCheckAssert.True(!result.RequestedLoaded, "a failing open is not a loaded language");
                SelfCheckAssert.True(result.Problems.Count > 0, "the I/O failure is reported");
            }
            finally
            {
                Clear();
            }
        }

        private static void StartupGate()
        {
            SelfCheckAssert.True(!LanguageStartup.ShouldApply(true, true), "smoke mode never applies");
            SelfCheckAssert.True(!LanguageStartup.ShouldApply(true, false), "smoke mode, no internet: not applied");
            SelfCheckAssert.True(!LanguageStartup.ShouldApply(false, false), "offline box path: not applied");
            SelfCheckAssert.True(LanguageStartup.ShouldApply(false, true), "online normal mode applies");
        }

        // ---- settings page switch ----

        private static void SwitchUnsupported()
        {
            try
            {
                LanguageStartup.Install("es_ES", true, Files(CannedEnUsAndEs()), null);
                bool ok = LanguageStartup.Switch("Klingon", Files(CannedEnUsAndEs()), null);
                SelfCheckAssert.True(!ok, "unsupported name is refused");
                SelfCheckAssert.Equal("Hola", ResourceText.Get("GREETING", "x"), "previous language stays");
            }
            finally
            {
                Clear();
            }
        }

        private static void SwitchMissingFile()
        {
            try
            {
                LanguageStartup.Install("es_ES", true, Files(CannedEnUsAndEs()), null);
                bool ok = LanguageStartup.Switch("Portugu\u00eas (Brasil)", Files(CannedEnUsAndEs()), null);
                SelfCheckAssert.True(!ok, "pt_BR has no canned file, so the switch is refused");
                SelfCheckAssert.Equal("Hola", ResourceText.Get("GREETING", "x"), "previous dictionary is kept");

                ok = LanguageStartup.Switch("English", Files(CannedEnUsAndEs()), null);
                SelfCheckAssert.True(ok, "English switch succeeds");
                SelfCheckAssert.Equal("Hello", ResourceText.Get("GREETING", "x"), "English after the switch");
            }
            finally
            {
                Clear();
            }
        }

        // ---- embedded files and the offline box ----

        // Fails when csproj does not embed Languages\*.resx (see REPORT). Reads the manifest only; no file on disk is opened.
        private static void EmbeddedEnUsPresent()
        {
            using (Stream stream = LanguageStartup.OpenEmbedded("en_US"))
            {
                SelfCheckAssert.NotNull(stream, "ArisenStudio.Languages.en_US.resx is embedded");
                string problem;
                IReadOnlyDictionary<string, string> values = ResxLanguageLoader.LoadStream(stream, out problem);
                SelfCheckAssert.True(problem == null, "embedded en_US reads without a problem");
                SelfCheckAssert.True(values.Count >= 500, "embedded en_US has its strings (old file: 573)");
                SelfCheckAssert.Equal("You must be connected to the Internet to use this application.", values["NO_INTERNET_CONNECTION"], "en_US offline text");
            }
        }

        // The offline box (FullShellIntegration) runs with no dictionary. Its English fallback must equal the old en_US text.
        private static void OfflineBoxFallback()
        {
            try
            {
                Clear();
                const string fallback = "You must be connected to the Internet to use this application.";
                SelfCheckAssert.Equal(fallback, ResourceText.Get("NO_INTERNET_CONNECTION", fallback), "offline text with no dictionary");

                using (Stream stream = LanguageStartup.OpenEmbedded("en_US"))
                {
                    string problem;
                    IReadOnlyDictionary<string, string> values = ResxLanguageLoader.LoadStream(stream, out problem);
                    SelfCheckAssert.Equal(values["NO_INTERNET_CONNECTION"], fallback, "fallback literal equals en_US");
                }
            }
            finally
            {
                Clear();
            }
        }
    }
}
#endif

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace ArisenStudio.Localization
{
    /// <summary>
    /// Applies the saved UI language to <see cref="ResourceText"/>. The six DevExpress resx files are embedded in the
    /// assembly (csproj: EmbeddedResource Type="Non-Resx", manifest name ArisenStudio.Languages.{culture}.resx) and read
    /// through <see cref="ResxLanguageLoader"/>: plain XML, no ResourceManager, no WinForms, so it runs under Mono.
    ///
    /// What gets installed: en_US first, then the chosen culture on top. A key the chosen language lacks shows its en_US
    /// text. For the English choice only en_US is installed. A key in neither file keeps the caller's English fallback
    /// (the order of <see cref="ResourceText.Get(string, string)"/>).
    ///
    /// Never throws. A missing or unreadable file is reported through the log callback and the English text stays in use.
    /// No network, no process, no file write, no culture change: every string comes through the dictionary, so
    /// CurrentUICulture is not needed.
    ///
    /// Where it runs: FullShellIntegration.Attach, after the internet check and before ShellController.Attach, and only when
    /// <see cref="ShouldApply"/> says so. Nothing here runs on the UI thread before the shell exists.
    /// </summary>
    public static class LanguageStartup
    {
        /// <summary>Manifest name prefix of the embedded resx files: ArisenStudio.Languages.en_US.resx and so on.</summary>
        public const string ResourcePrefix = "ArisenStudio.Languages.";

        /// <summary>Manifest name suffix of the embedded resx files.</summary>
        public const string ResourceSuffix = ".resx";

        /// <summary>
        /// True when the saved language may be applied at start-up. Smoke mode never applies it. In normal mode it is applied
        /// only when the internet check passed: the old app applied the saved language on the online branch after the
        /// database load (Forms/Windows/MainWindow.cs:387-392), and the offline box ran before that with en_US
        /// (DEV-q090-b107). Keeping the gate keeps that order.
        /// </summary>
        public static bool ShouldApply(bool smokeMode, bool internetConnected)
        {
            return !smokeMode && internetConnected;
        }

        /// <summary>
        /// Installs the saved language once at start-up. <paramref name="savedName"/> is AppHost.Settings.Language (a display
        /// name such as "Espa\u00f1ol"; null or an unknown value means English). <paramref name="log"/> may be null.
        /// </summary>
        public static LanguageLoadResult Apply(string savedName, Action<string> log)
        {
            return Install(LanguageCatalog.CultureFor(savedName), true, OpenEmbedded, log);
        }

        /// <summary>
        /// The Settings page changed the language (ShellServices.SwitchLanguage). Returns true when the chosen language's own
        /// file loaded and the dictionary was replaced. On false the previous dictionary stays, and the controller puts the
        /// old language back in the combo.
        /// </summary>
        public static bool Switch(string name, Action<string> log)
        {
            return Switch(name, OpenEmbedded, log);
        }

        /// <summary>Same as the public <see cref="Switch(string, Action{string})"/> with the resource opener injected (self-checks).</summary>
        internal static bool Switch(string name, Func<string, Stream> open, Action<string> log)
        {
            string culture = LanguageCatalog.CultureForName(name);
            if (culture == null)
            {
                Report(log, "Language not supported: " + (name ?? "(none)"));
                return false;
            }

            LanguageLoadResult result = Install(culture, false, open, log);
            return result.RequestedLoaded;
        }

        /// <summary>
        /// Reads the en_US file, then the chosen culture's file over it, and installs the merged dictionary with
        /// <see cref="ResourceText.SetDictionary"/>. With <paramref name="fallbackToEnglish"/> false and the chosen culture not
        /// loaded, the dictionary is left as it was. Internal so the self-checks can pass canned streams.
        /// </summary>
        internal static LanguageLoadResult Install(string culture, bool fallbackToEnglish, Func<string, Stream> open, Action<string> log)
        {
            string wanted = string.IsNullOrEmpty(culture) ? LanguageCatalog.DefaultCulture : culture;
            LanguageLoadResult result = new LanguageLoadResult(wanted);
            try
            {
                Dictionary<string, string> merged = new Dictionary<string, string>(StringComparer.Ordinal);
                bool englishLoaded = Overlay(merged, LanguageCatalog.DefaultCulture, open, result, log);

                if (string.Equals(wanted, LanguageCatalog.DefaultCulture, StringComparison.Ordinal))
                {
                    result.RequestedLoaded = englishLoaded;
                }
                else
                {
                    result.RequestedLoaded = Overlay(merged, wanted, open, result, log);
                }

                if (!result.RequestedLoaded && !fallbackToEnglish)
                {
                    return result;
                }

                ResourceText.SetDictionary(merged);
                result.Installed = true;
                result.EntryCount = merged.Count;
            }
            catch (Exception ex)
            {
                // Start-up must not stop the application. Nothing was installed, so the English fallbacks stay in use.
                string text = "Language " + wanted + " not applied: " + ex.Message;
                result.AddProblem(text);
                Report(log, "Saved language: " + text);
            }

            return result;
        }

        /// <summary>The embedded resx stream for a culture, or null when it is not embedded.</summary>
        internal static Stream OpenEmbedded(string culture)
        {
            return typeof(LanguageStartup).Assembly.GetManifestResourceStream(ResourcePrefix + culture + ResourceSuffix);
        }

        // Adds one culture's entries to the merged dictionary. Returns false (and records why) when the file is missing or broken.
        private static bool Overlay(Dictionary<string, string> merged, string culture, Func<string, Stream> open, LanguageLoadResult result, Action<string> log)
        {
            string problem = null;
            IReadOnlyDictionary<string, string> values = null;
            try
            {
                using (Stream stream = open == null ? null : open(culture))
                {
                    if (stream == null)
                    {
                        problem = "no resx embedded for " + culture + " (check the csproj EmbeddedResource entry)";
                    }
                    else
                    {
                        values = ResxLanguageLoader.LoadStream(stream, out problem);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException || ex is ArgumentException)
            {
                problem = ex.Message;
            }

            if (problem != null || values == null)
            {
                string text = culture + ": " + (problem ?? "no entries");
                result.AddProblem(text);
                Report(log, "Saved language: " + text);
                return false;
            }

            foreach (KeyValuePair<string, string> pair in values)
            {
                merged[pair.Key] = pair.Value;
            }

            return true;
        }

        private static void Report(Action<string> log, string message)
        {
            if (log == null)
            {
                return;
            }

            try
            {
                log(message);
            }
            catch (Exception)
            {
                // A failing logger must not stop start-up.
            }
        }
    }

    /// <summary>What <see cref="LanguageStartup"/> did. Read-only for callers; the self-checks and the log use it.</summary>
    public sealed class LanguageLoadResult
    {
        private readonly List<string> problems = new List<string>();

        internal LanguageLoadResult(string requested)
        {
            Requested = requested;
        }

        /// <summary>The resx culture that was asked for (en_US when the saved value was empty or unknown).</summary>
        public string Requested { get; private set; }

        /// <summary>True when the requested culture's own file loaded (for English: en_US).</summary>
        public bool RequestedLoaded { get; internal set; }

        /// <summary>True when the dictionary was replaced. False when nothing was installed (English fallbacks stay).</summary>
        public bool Installed { get; internal set; }

        /// <summary>The number of entries in the installed dictionary (0 for English fallbacks only).</summary>
        public int EntryCount { get; internal set; }

        /// <summary>One line per file or step that failed. Empty when everything loaded.</summary>
        public IList<string> Problems
        {
            get { return problems.AsReadOnly(); }
        }

        internal void AddProblem(string text)
        {
            problems.Add(text);
        }
    }
}

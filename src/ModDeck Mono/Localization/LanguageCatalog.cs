using System;
using System.Collections.Generic;

namespace ArisenStudio.Localization
{
    /// <summary>
    /// The languages the old app offers: the display name each one is saved under (AppHost.Settings.Language) and the
    /// resx culture whose text it loads (Languages/&lt;culture&gt;.resx). The names and their order are the old combo's
    /// (Forms/Windows/MainWindow.cs:4637-4645), and are the same six names Forms/Pages/SettingsPage.cs lists at lines 29-36.
    /// The old map has a commented-out "Portugues" (pt_PT) entry; it is not offered here either.
    /// Pure string handling: no file, no network, no WinForms.
    /// </summary>
    public static class LanguageCatalog
    {
        /// <summary>The language every other language falls back to, and the one the old app starts in.</summary>
        public const string DefaultCulture = "en_US";

        /// <summary>The name saved for the default language (Models/Configuration/SettingsData.cs:28 default).</summary>
        public const string DefaultName = "English";

        private sealed class Entry
        {
            public Entry(string name, string culture)
            {
                Name = name;
                Culture = culture;
            }

            public string Name { get; private set; }

            public string Culture { get; private set; }
        }

        // Non-ASCII letters are escapes, as in SettingsPage.cs, so the source file stays ASCII.
        private static readonly Entry[] Entries =
        {
            new Entry("English", "en_US"),
            new Entry("Espa\u00f1ol", "es_ES"),
            new Entry("Portugu\u00eas (Brasil)", "pt_BR"),
            new Entry("Rom\u00e2n\u0103", "ro_RO"),
            new Entry("Svenska", "sv_SE"),
            new Entry("T\u00fcrk\u00e7e", "tr_TR")
        };

        /// <summary>The display names, in the old combo's order.</summary>
        public static IList<string> DisplayNames
        {
            get
            {
                List<string> names = new List<string>(Entries.Length);
                foreach (Entry entry in Entries)
                {
                    names.Add(entry.Name);
                }

                return names.AsReadOnly();
            }
        }

        /// <summary>True when the text is exactly one of the display names the old app saves.</summary>
        public static bool IsSupportedName(string name)
        {
            return CultureForName(name) != null;
        }

        /// <summary>
        /// The resx culture for an exact display name ("Espa\u00f1ol" gives "es_ES"), or null when the name is not one of the six.
        /// Surrounding white space is ignored; the comparison is otherwise exact, as in the old GetLanguageResource.
        /// </summary>
        public static string CultureForName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            string trimmed = name.Trim();
            foreach (Entry entry in Entries)
            {
                if (string.Equals(entry.Name, trimmed, StringComparison.Ordinal))
                {
                    return entry.Culture;
                }
            }

            return null;
        }

        /// <summary>
        /// The resx culture to load for a saved value. A display name maps through <see cref="CultureForName"/>. A resx code
        /// ("es_ES", "es-ES", "es") maps through <see cref="ResxLanguageLoader.NormalizeCulture"/>. Null, empty or unknown
        /// input gives <see cref="DefaultCulture"/>, so the result is always one of the six culture names.
        /// </summary>
        public static string CultureFor(string savedValue)
        {
            if (string.IsNullOrWhiteSpace(savedValue))
            {
                return DefaultCulture;
            }

            string byName = CultureForName(savedValue);
            if (byName != null)
            {
                return byName;
            }

            return ResxLanguageLoader.NormalizeCulture(savedValue);
        }

        /// <summary>The display name for a resx culture, or <see cref="DefaultName"/> when the culture is not one of the six.</summary>
        public static string NameForCulture(string culture)
        {
            foreach (Entry entry in Entries)
            {
                if (string.Equals(entry.Culture, culture, StringComparison.Ordinal))
                {
                    return entry.Name;
                }
            }

            return DefaultName;
        }
    }
}

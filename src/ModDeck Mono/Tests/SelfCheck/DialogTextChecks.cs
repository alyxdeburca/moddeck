#if SELFCHECK
using System;
using System.Collections.Generic;
using System.Resources;
using ArisenStudio.Localization;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Checks for <see cref="DialogText.Get"/>: the installed language first (including the .resx target of a Mono short
    /// key), then the legacy manager, then the English fallback. The legacy manager is an in-memory subclass, so no resource
    /// file is read. Each check leaves <see cref="ResourceText"/> with an empty dictionary.
    /// Not compiled or run when written. Registration: SelfCheckRunner.Run calls <c>DialogTextChecks.AddTo(cases);</c>
    /// after <c>LanguageChecks.AddTo(cases);</c>.
    /// </summary>
    internal static class DialogTextChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("Language.DialogText.FallbackWhenNothingInstalled", FallbackWhenNothingInstalled));
            cases.Add(new SelfCheckCase("Language.DialogText.NullLegacyIsEnglish", NullLegacyIsEnglish));
            cases.Add(new SelfCheckCase("Language.DialogText.LegacyUsedWhenDictionaryEmpty", LegacyUsedWhenDictionaryEmpty));
            cases.Add(new SelfCheckCase("Language.DialogText.LegacyUsedWhenDictionaryMissesKey", LegacyUsedWhenDictionaryMissesKey));
            cases.Add(new SelfCheckCase("Language.DialogText.DictionaryWinsOverLegacy", DictionaryWinsOverLegacy));
            cases.Add(new SelfCheckCase("Language.DialogText.MissingKeyInBothIsFallback", MissingKeyInBothIsFallback));
            cases.Add(new SelfCheckCase("Language.DialogText.MissingManifestIsFallback", MissingManifestIsFallback));
            cases.Add(new SelfCheckCase("Language.DialogText.EmptyKeyIsFallback", EmptyKeyIsFallback));
            cases.Add(new SelfCheckCase("Language.DialogText.NullFallbackStaysNull", NullFallbackStaysNull));
            cases.Add(new SelfCheckCase("Language.DialogText.ShortKeyUsesInstalledTarget", ShortKeyUsesInstalledTarget));
            cases.Add(new SelfCheckCase("Language.DialogText.ShortKeyWithoutLanguageIsFallback", ShortKeyWithoutLanguageIsFallback));
        }

        // A ResourceManager whose answers are canned in memory. GetString is virtual on ResourceManager.
        private sealed class CannedManager : ResourceManager
        {
            private readonly Dictionary<string, string> _values;
            private readonly bool _throwsMissingManifest;

            public CannedManager(Dictionary<string, string> values, bool throwsMissingManifest)
            {
                _values = values;
                _throwsMissingManifest = throwsMissingManifest;
            }

            public override string GetString(string name)
            {
                if (_throwsMissingManifest)
                {
                    throw new MissingManifestResourceException("canned: no manifest");
                }

                string value;
                return _values.TryGetValue(name, out value) ? value : null;
            }
        }

        private static Dictionary<string, string> Values(params string[] keyValue)
        {
            Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i + 1 < keyValue.Length; i += 2)
            {
                values[keyValue[i]] = keyValue[i + 1];
            }

            return values;
        }

        // Runs the body with the given dictionary installed, then restores an empty dictionary.
        private static void WithDictionary(IDictionary<string, string> values, Action body)
        {
            ResourceText.SetDictionary(values);
            try
            {
                body();
            }
            finally
            {
                ResourceText.SetDictionary(null);
            }
        }

        private static void FallbackWhenNothingInstalled()
        {
            ResourceText.SetDictionary(null);
            SelfCheckAssert.Equal("Cancel", DialogText.Get(null, "LABEL_CANCEL", "Cancel"), "no dictionary and no legacy gives the fallback");
        }

        private static void NullLegacyIsEnglish()
        {
            ResourceText.SetDictionary(null);
            SelfCheckAssert.Equal("Save", DialogText.Get(null, "LABEL_SAVE", "Save"), "null legacy is the English fallback");
        }

        private static void LegacyUsedWhenDictionaryEmpty()
        {
            ResourceText.SetDictionary(null);
            CannedManager legacy = new CannedManager(Values("LABEL_SAVE", "Legacy save"), false);
            SelfCheckAssert.Equal("Legacy save", DialogText.Get(legacy, "LABEL_SAVE", "Save"), "legacy value is used when the dictionary is empty");
        }

        private static void LegacyUsedWhenDictionaryMissesKey()
        {
            CannedManager legacy = new CannedManager(Values("LABEL_SAVE", "Legacy save"), false);
            WithDictionary(Values("OTHER_KEY", "Installed other"), delegate
            {
                SelfCheckAssert.Equal("Legacy save", DialogText.Get(legacy, "LABEL_SAVE", "Save"), "legacy is used when the dictionary has no value for this key");
            });
        }

        private static void DictionaryWinsOverLegacy()
        {
            CannedManager legacy = new CannedManager(Values("LABEL_SAVE", "Legacy save"), false);
            WithDictionary(Values("LABEL_SAVE", "Installed save"), delegate
            {
                SelfCheckAssert.Equal("Installed save", DialogText.Get(legacy, "LABEL_SAVE", "Save"), "the installed dictionary wins over the legacy manager");
            });
        }

        private static void MissingKeyInBothIsFallback()
        {
            CannedManager legacy = new CannedManager(Values(), false);
            WithDictionary(Values(), delegate
            {
                SelfCheckAssert.Equal("Cancel", DialogText.Get(legacy, "LABEL_CANCEL", "Cancel"), "a key in neither source gives the English fallback");
            });
        }

        private static void MissingManifestIsFallback()
        {
            ResourceText.SetDictionary(null);
            CannedManager legacy = new CannedManager(Values("LABEL_SAVE", "Legacy save"), true);
            SelfCheckAssert.Equal("Save", DialogText.Get(legacy, "LABEL_SAVE", "Save"), "a legacy manager that throws MissingManifestResourceException gives the fallback");
        }

        private static void EmptyKeyIsFallback()
        {
            ResourceText.SetDictionary(null);
            CannedManager legacy = new CannedManager(Values(string.Empty, "Legacy empty"), false);
            SelfCheckAssert.Equal("Fallback", DialogText.Get(legacy, string.Empty, "Fallback"), "an empty key gives the fallback without a lookup");
        }

        private static void NullFallbackStaysNull()
        {
            ResourceText.SetDictionary(null);
            SelfCheckAssert.Equal<string>(null, DialogText.Get(null, "LABEL_SAVE", null), "a null fallback with no source stays null, as the old Lookup did");
        }

        private static void ShortKeyUsesInstalledTarget()
        {
            WithDictionary(Values("LABEL_CATEGORY", "Kategorie"), delegate
            {
                SelfCheckAssert.Equal("Kategorie", DialogText.Get(null, "CATEGORY", "Category"), "a Mono short key resolves to the installed .resx target");
            });
        }

        private static void ShortKeyWithoutLanguageIsFallback()
        {
            ResourceText.SetDictionary(null);
            SelfCheckAssert.Equal("Category", DialogText.Get(null, "CATEGORY", "Category"), "with no language installed a short key keeps the caller's English, not the en_US table");
        }
    }
}
#endif

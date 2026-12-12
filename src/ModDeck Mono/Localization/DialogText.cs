using System;
using System.Resources;

namespace ArisenStudio.Localization
{
    /// <summary>
    /// The one caption and message lookup for the dialogs and tool forms. The order is:
    ///   1. The saved language installed in <see cref="ResourceText"/> (by the start-up loader, <see cref="ResxLanguageLoader"/>).
    ///      A Mono short key (CATEGORY, NAME, ...) also resolves through its .resx target (LABEL_CATEGORY, ...) in the saved
    ///      language, using <see cref="AliasedText"/>'s alias table. Only the installed dictionary is read here; the en_US
    ///      text that <see cref="AliasedText"/> falls back to is NOT used, so the English fallback the screen was written
    ///      against is kept when no language is installed.
    ///   2. The legacy <see cref="ResourceManager"/> the form was given, when it is not null and has a value.
    ///   3. The English fallback the caller passes.
    ///
    /// Missing-key rule: a key with no value in steps 1 or 2 gives the English fallback. A legacy manager that throws
    /// <see cref="MissingManifestResourceException"/> counts as having no value. Nothing here throws for a missing key.
    /// A null or empty key returns the fallback.
    ///
    /// Not compiled or run when written. Thread safety is that of <see cref="ResourceText"/> (copy on write, no lock on read).
    /// </summary>
    public static class DialogText
    {
        /// <summary>
        /// Text for the key. <paramref name="legacy"/> may be null (no legacy source); it is consulted only when the installed
        /// language has no value for the key.
        /// </summary>
        /// <param name="legacy">The form's old-style ResourceManager, or null.</param>
        /// <param name="key">The resource key, for example "LABEL_CANCEL".</param>
        /// <param name="englishFallback">The English text to show when neither source has a value. May be null.</param>
        public static string Get(ResourceManager legacy, string key, string englishFallback)
        {
            if (string.IsNullOrEmpty(key))
            {
                return englishFallback;
            }

            string installed = InstalledText(key);
            if (installed != null)
            {
                return installed;
            }

            if (legacy != null)
            {
                try
                {
                    string value = legacy.GetString(key);
                    if (!string.IsNullOrEmpty(value))
                    {
                        return value;
                    }
                }
                catch (MissingManifestResourceException)
                {
                    // No resources for this manager: the English fallback below.
                }
            }

            return englishFallback;
        }

        // The installed language's text for the key, or for the .resx target of a Mono short key. Null when the installed
        // dictionary has no value (including when no language is installed at all).
        private static string InstalledText(string key)
        {
            string value = ResourceText.Localizer(key);
            if (value == null && AliasedText.IsAlias(key))
            {
                value = ResourceText.Localizer(AliasedText.TargetKey(key));
            }

            return value;
        }
    }
}

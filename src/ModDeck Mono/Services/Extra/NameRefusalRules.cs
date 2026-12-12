using System;
using System.Linq;

namespace ArisenStudio.Services.Extra
{
    /// <summary>
    /// Settled decision D-85 ("Refuse BOTH"): refuse blank package names and empty game-save creator names. Pure: no file,
    /// no console, no request. Delaunay, 2026-11-28. Checked by ToolRules.NameRefusal.* (Tests/SelfCheck/ToolRuleChecks.cs).
    /// </summary>
    public static class NameRefusalRules
    {
        /// <summary>
        /// True for a package name with no usable text: null, empty, only spaces, or only dots and spaces (for example "." or "...").
        /// </summary>
        public static bool IsBlankPackageName(string name)
        {
            return string.IsNullOrWhiteSpace(name) || name.Trim(' ', '.').Length == 0;
        }

        /// <summary>
        /// True when no creator name remains: the text is empty, or every part between the old separators ('/' and '&amp;') is blank.
        /// The creator is used as a download folder name, so an empty one cannot be installed.
        /// </summary>
        public static bool IsEmptyCreatorName(string createdBy)
        {
            if (string.IsNullOrWhiteSpace(createdBy))
            {
                return true;
            }

            return createdBy.Split(new char[] { '/', '&' }).All(part => string.IsNullOrWhiteSpace(part));
        }

        /// <summary>
        /// Package read guard (Delaunay, 2026-11-28). Plain strings only, so the rule does not depend on the old-tree PackageItemData.
        /// The old type reads Name and ContentId inside its path properties and reads Rap inside IsRapRequired; with a null field
        /// those reads throw. The adapter asks this rule first, so a null field is refused (or treated as "no RAP") instead.
        /// </summary>
        public static class PackageReadRules
        {
            /// <summary>True when both the name and the content id are present: the install and uninstall paths need them.</summary>
            public static bool HasNameAndContentId(string name, string contentId)
            {
                return !string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(contentId);
            }

            /// <summary>True when the package name is present (the uninstall path needs only the name).</summary>
            public static bool HasName(string name)
            {
                return !string.IsNullOrWhiteSpace(name);
            }

            /// <summary>
            /// Whether the RAP file is downloaded and installed. Same result as the old IsRapRequired && !IsRapMissing for a
            /// non-null Rap: required unless Rap is "NOT REQUIRED" with no URL; missing when Rap is "MISSING" or empty.
            /// A null Rap is treated as no RAP (the old code would have thrown here).
            /// </summary>
            public static bool IncludeRap(string rap, string url)
            {
                if (string.IsNullOrEmpty(rap))
                {
                    return false;
                }

                bool required = !string.Equals(rap, "NOT REQUIRED", StringComparison.Ordinal) || !string.IsNullOrEmpty(url);
                bool missing = string.Equals(rap, "MISSING", StringComparison.Ordinal);
                return required && !missing;
            }
        }
    }
}

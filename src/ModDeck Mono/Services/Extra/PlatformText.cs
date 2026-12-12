using System;

namespace ArisenStudio.Services.Extra
{
    /// <summary>
    /// Maps platform text to <see cref="Platform"/> without a silent default. <see cref="Parse"/> returns null for text it
    /// does not know, so the caller decides what an unknown platform means (refuse, report, or skip) instead of receiving PS3.
    /// Text is compared ignoring case and surrounding white space. Accepted text:
    /// the enum descriptions ("PlayStation 3", "PlayStation 4", "Xbox 360") and enum names ("PS3", "PS4", "XBOX360", and
    /// "Xbox360" in any case); "XBOX", the short form the old ModItemData.GetPlatform switch read; and the eight profile-combo texts in NewProfileDialog
    /// (Forms/Dialogs/NewProfileDialog.cs:79-86 in the port tree). Pure: no UI, no I/O, no network.
    /// </summary>
    internal static class PlatformText
    {
        /// <summary>
        /// The platform for <paramref name="text"/>, or null when the text is empty, null, or not one of the accepted texts.
        /// </summary>
        public static Platform? Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            // Keys are upper case; the comparison is invariant, so case variants all reach the same case label.
            switch (text.Trim().ToUpperInvariant())
            {
                case "PLAYSTATION 3":
                case "PLAYSTATION 3 (FAT)":
                case "PLAYSTATION 3 (SLIM)":
                case "PLAYSTATION 3 (SUPER SLIM)":
                case "PS3":
                    return Platform.PS3;

                case "PLAYSTATION 4":
                case "PLAYSTATION 4 (ALL MODELS)":
                case "PS4":
                    return Platform.PS4;

                case "XBOX 360":
                case "XBOX 360 (FAT/WHITE)":
                case "XBOX 360 ELITE (FAT/BLACK)":
                case "XBOX 360 S (SLIM)":
                case "XBOX 360 E (SLIM E)":
                case "XBOX360":
                case "XBOX":
                    return Platform.XBOX360;

                default:
                    return null;
            }
        }
    }
}

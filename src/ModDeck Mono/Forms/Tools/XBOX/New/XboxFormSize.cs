using System;
using System.Drawing;

namespace ArisenStudio.Forms.Tools.XBOX
{
    /// <summary>
    /// Sizes of the Xbox tool forms. The old designer sizes are pixels at the old 16 px font; they are scaled to the current
    /// font height with the rule Delaunay used for the PS3 and Xbox Console Manager (old size x font height / 16). Pure.
    /// Checked by Tests/SelfCheck/XboxFormSizeChecks.cs (#if SELFCHECK).
    /// </summary>
    internal static class XboxFormSize
    {
        /// <summary>The font height the old designer sizes were measured at.</summary>
        public const int DesignFontHeight = 16;

        /// <summary>One design pixel count scaled to the font height (rounded). A font height of zero or less keeps the design value.</summary>
        public static int Scale(int designPixels, int fontHeight)
        {
            if (fontHeight <= 0)
            {
                return designPixels;
            }

            return (int)Math.Round(designPixels * (double)fontHeight / DesignFontHeight);
        }

        /// <summary>A design size scaled to the font height.</summary>
        public static Size Scale(int designWidth, int designHeight, int fontHeight)
        {
            return new Size(Scale(designWidth, fontHeight), Scale(designHeight, fontHeight));
        }

        /// <summary>
        /// The scaled size, but never smaller than the size the content needs: a control that would be clipped
        /// makes the form grow instead.
        /// </summary>
        public static Size AtLeast(Size scaled, Size needed)
        {
            return new Size(Math.Max(scaled.Width, needed.Width), Math.Max(scaled.Height, needed.Height));
        }
    }
}

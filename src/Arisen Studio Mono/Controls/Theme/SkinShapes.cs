using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace ArisenStudio.Controls
{
    /// <summary>
    /// Rounded fills and outlines for the dark skin (cards, pills, capsule buttons). Graphics-level static calls, so an owner-drawn
    /// control (for example a navigation row) can use them inside its own paint. The radius is clamped by <see cref="ClampRadius" />,
    /// which is pure and checked by Tests/SelfCheck/VisualWaveA1Checks.cs.
    /// </summary>
    public static class SkinShapes
    {
        /// <summary>The radius actually used: never negative, never more than half the smaller side (a pill at most). Pure.</summary>
        public static int ClampRadius(int radius, int width, int height)
        {
            if (width <= 0 || height <= 0)
            {
                return 0;
            }

            int largest = Math.Min(width, height) / 2;
            return Math.Max(0, Math.Min(radius, largest));
        }

        /// <summary>The outline of a rounded rectangle (square corners when the radius is 0).</summary>
        public static GraphicsPath RoundedPath(Rectangle bounds, int radius)
        {
            int rad = ClampRadius(radius, bounds.Width, bounds.Height);
            GraphicsPath path = new GraphicsPath();
            if (rad == 0)
            {
                path.AddRectangle(bounds);
                return path;
            }

            int d = rad * 2;
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        /// <summary>Fills a rounded rectangle with a solid colour. The caller's graphics state is preserved.</summary>
        public static void Fill(Graphics g, Rectangle bounds, int radius, Color fill)
        {
            if (g == null || bounds.Width <= 0 || bounds.Height <= 0)
            {
                return;
            }

            SmoothingMode prev = g.SmoothingMode;
            if (radius > 0)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
            }
            try
            {
                using (GraphicsPath path = RoundedPath(bounds, radius))
                using (SolidBrush brush = new SolidBrush(fill))
                {
                    g.FillPath(brush, path);
                }
            }
            finally
            {
                g.SmoothingMode = prev;
            }
        }

        /// <summary>Draws a 1 px rounded outline inside the bounds. The caller's graphics state is preserved.</summary>
        public static void Outline(Graphics g, Rectangle bounds, int radius, Color line)
        {
            if (g == null || bounds.Width <= 1 || bounds.Height <= 1)
            {
                return;
            }

            SmoothingMode prev = g.SmoothingMode;
            if (radius > 0)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
            }
            try
            {
                Rectangle inner = new Rectangle(bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);
                using (GraphicsPath path = RoundedPath(inner, radius))
                using (Pen pen = new Pen(line))
                {
                    g.DrawPath(pen, path);
                }
            }
            finally
            {
                g.SmoothingMode = prev;
            }
        }
    }

    /// <summary>
    /// WCAG contrast ratio between two colours (relative luminance, sRGB). Pure. Used to pin the skin's legible disabled colour.
    /// </summary>
    public static class ColourContrast
    {
        public static double RelativeLuminance(Color colour)
        {
            return 0.2126 * Linear(colour.R) + 0.7152 * Linear(colour.G) + 0.0722 * Linear(colour.B);
        }

        /// <summary>The ratio from 1 (no contrast) to 21 (black on white).</summary>
        public static double Ratio(Color a, Color b)
        {
            double la = RelativeLuminance(a);
            double lb = RelativeLuminance(b);
            double light = Math.Max(la, lb);
            double dark = Math.Min(la, lb);
            return (light + 0.05) / (dark + 0.05);
        }

        private static double Linear(int channel)
        {
            double s = channel / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
    }
}

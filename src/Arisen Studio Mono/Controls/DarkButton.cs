using System;
using System.Drawing;
using System.Windows.Forms;

namespace ArisenStudio.Controls
{
    /// <summary>
    /// The colours of <see cref="DarkButton"/>. Pure, checked by Tests/SelfCheck/VisualWaveA1Checks.cs.
    /// </summary>
    public static class DarkButtonPalette
    {
        /// <summary>The face colour by state: the panel colour, the hover colour, or the pressed colour.</summary>
        public static Color Face(bool enabled, bool hovered, bool pressed)
        {
            if (!enabled)
            {
                return OldDarkSkin.Panel;
            }
            if (pressed)
            {
                return OldDarkSkin.Selection;
            }
            return hovered ? OldDarkSkin.Hover : OldDarkSkin.Panel;
        }

        /// <summary>The caption colour: the skin text when enabled, the legible disabled colour when not (the framework's disabled look is not used).</summary>
        public static Color Caption(bool enabled)
        {
            return enabled ? OldDarkSkin.Text : OldDarkSkin.Disabled;
        }
    }

    /// <summary>
    /// A button drawn by the skin: a flat face with a 1 px border, hover and pressed faces, and the caption in the skin text colour or,
    /// when the button is disabled, in <see cref="OldDarkSkin.Disabled"/>. The framework's disabled caption (an embossed grey) is not used,
    /// so the disabled text is legible on the dark surfaces. Click, Enabled, Text and Font behave as a Button.
    /// </summary>
    public class DarkButton : Button
    {
        private bool _hovered;
        private bool _pressed;
        private int _radius;
        private bool _isPrimary;

        /// <summary>Corner radius in px. 0 (default) draws a crisp machined button; above 0 draws a rounded button.</summary>
        public int Radius
        {
            get { return _radius; }
            set
            {
                _radius = value < 0 ? 0 : value;
                Invalidate();
            }
        }

        /// <summary>When true, paints the button as a primary Signal Vermilion call-to-action.</summary>
        public bool IsPrimary
        {
            get { return _isPrimary; }
            set
            {
                if (_isPrimary != value)
                {
                    _isPrimary = value;
                    Invalidate();
                }
            }
        }

        public DarkButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseMnemonic = false;
            BackColor = OldDarkSkin.Panel;
            ForeColor = OldDarkSkin.Text;
        }

        private string DisplayCaption()
        {
            return System.Text.RegularExpressions.Regex.Replace((Text ?? string.Empty).Replace("&&", "\u0001"), "&(?=\\S)", string.Empty)
                .Replace("\u0001", "&");
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            // The caption and the icon that OnPaint draws before it, measured here (CI run 37: the base measure left out the icon and the
            // last footer button was cut; run 38: adding to the base measure over-stretched the buttons). Absolute, not relative to the base.
            if (Image == null)
            {
                return base.GetPreferredSize(proposedSize);
            }

            Size text = TextRenderer.MeasureText(DisplayCaption(), Font, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            int pad = Font.Height / 2 + 2;
            return new Size(Image.Width + 6 + text.Width + pad * 2, Math.Max(text.Height, Image.Height) + 12);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hovered = false;
            _pressed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _pressed = true;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _pressed = false;
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (e == null || e.Graphics == null)
            {
                return;
            }

            Graphics g = e.Graphics;
            Rectangle bounds = ClientRectangle;
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                return;
            }

            int r = Radius > 0 ? Radius : 6;
            Color parentBack = Parent != null && Parent.BackColor.A == 255 ? Parent.BackColor : OldDarkSkin.Panel;
            using (SolidBrush behind = new SolidBrush(parentBack))
            {
                g.FillRectangle(behind, bounds);
            }

            Color faceColor;
            Color borderColor;
            Color textColor;

            if (_isPrimary && Enabled)
            {
                faceColor = _pressed ? OldDarkSkin.AccentPressed : (_hovered ? OldDarkSkin.AccentHover : OldDarkSkin.Accent);
                borderColor = faceColor;
                textColor = OldDarkSkin.AccentInk;
            }
            else if (!Enabled)
            {
                faceColor = OldDarkSkin.Panel;
                borderColor = OldDarkSkin.Border;
                textColor = OldDarkSkin.Disabled;
            }
            else
            {
                faceColor = _pressed ? OldDarkSkin.Selection : (_hovered ? OldDarkSkin.Hover : OldDarkSkin.SurfaceRaised);
                borderColor = _hovered ? OldDarkSkin.TextSubtle : OldDarkSkin.BorderStrong;
                textColor = OldDarkSkin.Text;
            }

            if (Radius > 0 || _isPrimary)
            {
                SkinShapes.Fill(g, bounds, r, faceColor);
                if (!_isPrimary || !Enabled)
                {
                    SkinShapes.Outline(g, bounds, r, borderColor);
                }
            }
            else
            {
                SkinShapes.Fill(g, bounds, 5, faceColor);
                SkinShapes.Outline(g, bounds, 5, borderColor);
            }

            // UseMnemonic is false, so a mnemonic text ("Help && Support", "&Save") is shown cleanly.
            string caption = DisplayCaption();
            if (Image != null)
            {
                int iconSize = Math.Min(16, Math.Min(Image.Width, Image.Height));
                int gap = 7;
                int textW = TextRenderer.MeasureText(g, caption, Font, new Size(int.MaxValue, bounds.Height),
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width;
                int total = iconSize + gap + textW;
                int x = bounds.X + Math.Max(8, (bounds.Width - total) / 2);
                Rectangle iconRect = new Rectangle(x, bounds.Y + (bounds.Height - iconSize) / 2, iconSize, iconSize);
                DrawTintedIcon(g, Image, iconRect, textColor);
                bounds = new Rectangle(x + iconSize + gap, bounds.Y, Math.Max(1, bounds.Right - (x + iconSize + gap)), bounds.Height);
                TextRenderer.DrawText(g, caption, Font, bounds, textColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                return;
            }

            TextRenderer.DrawText(g, caption, Font, bounds, textColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }

        private static void DrawTintedIcon(Graphics g, Image image, Rectangle dest, Color tint)
        {
            var prev = g.InterpolationMode;
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            try
            {
                var matrix = new System.Drawing.Imaging.ColorMatrix(new float[][]
                {
                    new float[] { 0, 0, 0, 0, 0 },
                    new float[] { 0, 0, 0, 0, 0 },
                    new float[] { 0, 0, 0, 0, 0 },
                    new float[] { 0, 0, 0, 1, 0 },
                    new float[] { tint.R / 255f, tint.G / 255f, tint.B / 255f, 0, 1 }
                });
                using (var attrs = new System.Drawing.Imaging.ImageAttributes())
                {
                    attrs.SetColorMatrix(matrix);
                    g.DrawImage(image, dest, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attrs);
                }
            }
            finally
            {
                g.InterpolationMode = prev;
            }
        }
    }
}

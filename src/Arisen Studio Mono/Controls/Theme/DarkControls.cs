using System;
using System.Drawing;
using System.Windows.Forms;

namespace ArisenStudio.Controls
{
    /// <summary>
    /// Pure colour and geometry decisions of the owner-drawn dark controls (DarkCheckBox, DarkRadioButton, DarkGroupBox,
    /// DarkProgressBar). No window is needed, so the decisions are checked by Tests/SelfCheck/DarkControlChecks.cs.
    /// The look: a flat dark box with a 1 px border, the blue accent for the check, the skin's text colour (DevExpress-like).
    /// </summary>
    public static class DarkControlPalette
    {
        /// <summary>The box size of a check or radio, in pixels.</summary>
        public const int BoxSize = 14;

        /// <summary>Signal Vermilion accent for checks, radio dots, and progress bars (#ff5a26).</summary>
        public static readonly Color Accent = OldDarkSkin.Accent;

        public static Color BoxBack(bool enabled)
        {
            return enabled ? OldDarkSkin.Input : OldDarkSkin.Panel;
        }

        /// <summary>
        /// The colour painted behind a dark check or radio: the parent's colour when the parent has an opaque one, else the control's own.
        /// Transparent and empty colours never paint (they would clear to nothing). Pure.
        /// </summary>
        public static Color PaintBack(Color parentBack, Color ownBack)
        {
            bool usable = parentBack != Color.Empty && parentBack != Color.Transparent && parentBack.A == 255;
            return usable ? parentBack : ownBack;
        }

        // A disabled box keeps the enabled border (a brighter disabled border would read as more active than the enabled box).
        public static Color BoxBorder(bool enabled)
        {
            return OldDarkSkin.Border;
        }

        public static Color Mark(bool enabled)
        {
            return enabled ? Accent : OldDarkSkin.Disabled;
        }

        public static Color Caption(bool enabled)
        {
            return enabled ? OldDarkSkin.Text : OldDarkSkin.Disabled;
        }

        /// <summary>The 1 px machined frame of a group box (#26292e).</summary>
        public static readonly Color FrameColour = OldDarkSkin.Border;

        public static Color GroupBack()
        {
            return OldDarkSkin.Panel;
        }

        public static Color ProgressTrack()
        {
            return OldDarkSkin.Input;
        }

        public static Color ProgressFill(bool enabled)
        {
            return enabled ? Accent : OldDarkSkin.Disabled;
        }

        /// <summary>
        /// The filled width of a progress track: value over the range minimum..maximum, clamped, as a share of the track width.
        /// A range of zero or less fills nothing.
        /// </summary>
        public static int ProgressWidth(int trackWidth, int minimum, int maximum, int value)
        {
            int span = maximum - minimum;
            if (trackWidth <= 0 || span <= 0)
            {
                return 0;
            }

            int clamped = Math.Max(minimum, Math.Min(value, maximum));
            return (int)((long)trackWidth * (clamped - minimum) / span);
        }

        /// <summary>The box rectangle of a check or radio in a control of the given client height, placed at the left.</summary>
        public static Rectangle BoxRectangle(int clientHeight)
        {
            int y = Math.Max(0, (clientHeight - BoxSize) / 2);
            return new Rectangle(2, y, BoxSize, BoxSize);
        }
    }

    /// <summary>
    /// A dark owner-drawn check box. Pages swap it in for a stock CheckBox (the designer code keeps its own reference to the
    /// old control, so a swap is done in the page code, not by the skin). The click and Checked behaviour are the base class's.
    /// </summary>
    public class DarkCheckBox : CheckBox
    {
        public DarkCheckBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = OldDarkSkin.Window;
            ForeColor = OldDarkSkin.Text;
            UseMnemonic = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            // The row behind the box and the label is the parent's colour (a group or panel), not the control's own default.
            g.Clear(DarkControlPalette.PaintBack(Parent == null ? Color.Empty : Parent.BackColor, BackColor));

            Rectangle box = DarkControlPalette.BoxRectangle(ClientSize.Height);
            bool filled = CheckState != CheckState.Unchecked;
            Color fill = filled ? DarkControlPalette.Mark(Enabled) : DarkControlPalette.BoxBack(Enabled);
            Color outline = filled ? DarkControlPalette.Mark(Enabled) : OldDarkSkin.BorderStrong;
            SkinShapes.Fill(g, box, 3, fill);
            SkinShapes.Outline(g, box, 3, outline);

            if (CheckState == CheckState.Checked)
            {
                Color checkInk = Enabled ? OldDarkSkin.AccentInk : OldDarkSkin.Panel;
                var prev = g.SmoothingMode;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                try
                {
                    using (Pen mark = new Pen(checkInk, 2F))
                    {
                        g.DrawLines(mark, new Point[]
                        {
                            new Point(box.X + 3, box.Y + 7),
                            new Point(box.X + 6, box.Y + 10),
                            new Point(box.X + 11, box.Y + 4)
                        });
                    }
                }
                finally
                {
                    g.SmoothingMode = prev;
                }
            }
            else if (CheckState == CheckState.Indeterminate)
            {
                Color checkInk = Enabled ? OldDarkSkin.AccentInk : OldDarkSkin.Panel;
                using (SolidBrush mark = new SolidBrush(checkInk))
                {
                    g.FillRectangle(mark, box.X + 3, box.Y + box.Height / 2 - 1, box.Width - 6, 2);
                }
            }

            Rectangle text = new Rectangle(box.Right + 8, 0, Math.Max(0, ClientSize.Width - box.Right - 8), ClientSize.Height);
            TextRenderer.DrawText(g, Text, Font, text, DarkControlPalette.Caption(Enabled),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>
    /// A dark owner-drawn radio button: the same box as the check, round, with the accent dot when checked.
    /// </summary>
    public class DarkRadioButton : RadioButton
    {
        public DarkRadioButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = OldDarkSkin.Window;
            ForeColor = OldDarkSkin.Text;
            UseMnemonic = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(DarkControlPalette.PaintBack(Parent == null ? Color.Empty : Parent.BackColor, BackColor));

            Rectangle box = DarkControlPalette.BoxRectangle(ClientSize.Height);
            var prev = g.SmoothingMode;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            try
            {
                using (SolidBrush back = new SolidBrush(DarkControlPalette.BoxBack(Enabled)))
                {
                    g.FillEllipse(back, box);
                }

                using (Pen border = new Pen(Checked ? DarkControlPalette.Mark(Enabled) : OldDarkSkin.BorderStrong))
                {
                    g.DrawEllipse(border, box.X, box.Y, box.Width - 1, box.Height - 1);
                }

                if (Checked)
                {
                    using (SolidBrush dot = new SolidBrush(DarkControlPalette.Mark(Enabled)))
                    {
                        g.FillEllipse(dot, box.X + 3, box.Y + 3, box.Width - 6, box.Height - 6);
                    }
                }
            }
            finally
            {
                g.SmoothingMode = prev;
            }

            Rectangle text = new Rectangle(box.Right + 8, 0, Math.Max(0, ClientSize.Width - box.Right - 8), ClientSize.Height);
            TextRenderer.DrawText(g, Text, Font, text, DarkControlPalette.Caption(Enabled),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>
    /// A dark owner-drawn group box: a Panel-coloured frame with a 1 px border, the caption in the skin's text colour on the
    /// top edge. Its child controls are drawn by the base class as usual.
    /// </summary>
    public class DarkGroupBox : GroupBox
    {
        public DarkGroupBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = DarkControlPalette.GroupBack();
            ForeColor = OldDarkSkin.Text;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);

            Size captionSize = TextRenderer.MeasureText(Text, Font);
            int top = captionSize.Height / 2;
            Rectangle frame = new Rectangle(0, top, Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height - top));
            SkinShapes.Outline(g, frame, 6, DarkControlPalette.FrameColour);

            int textW = Math.Min(captionSize.Width + 8, Math.Max(0, ClientSize.Width - 20));
            using (SolidBrush mask = new SolidBrush(BackColor))
            {
                g.FillRectangle(mask, 10, 0, textW, captionSize.Height);
            }
            Rectangle caption = new Rectangle(14, 0, Math.Max(0, ClientSize.Width - 24), captionSize.Height);
            TextRenderer.DrawText(g, Text, Font, caption, Enabled ? OldDarkSkin.TextMuted : OldDarkSkin.Disabled,
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>
    /// A dark owner-drawn progress bar: a dark track with the accent fill for the value. Same decisions as the other Dark controls.
    /// </summary>
    public class DarkProgressBar : ProgressBar
    {
        public DarkProgressBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
            BackColor = DarkControlPalette.ProgressTrack();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle area = new Rectangle(0, 0, Math.Max(0, ClientSize.Width), Math.Max(0, ClientSize.Height));
            SkinShapes.Fill(g, area, 4, DarkControlPalette.ProgressTrack());

            int width = DarkControlPalette.ProgressWidth(Math.Max(0, area.Width - 2), Minimum, Maximum, Value);
            if (width > 0)
            {
                SkinShapes.Fill(g, new Rectangle(1, 1, width, Math.Max(1, area.Height - 2)), 3, DarkControlPalette.ProgressFill(Enabled));
            }

            SkinShapes.Outline(g, area, 4, OldDarkSkin.Border);
        }
    }
}

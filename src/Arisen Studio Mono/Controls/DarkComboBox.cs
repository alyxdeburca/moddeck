using System;
using System.Drawing;
using System.Windows.Forms;

namespace ArisenStudio.Controls
{
    /// <summary>
    /// The colours and geometry of the dark combo box. Pure, so Tests/SelfCheck/VisualWaveA1Checks.cs checks it without a window.
    /// </summary>
    public static class DarkComboPalette
    {
        /// <summary>The closed box and the list background (#1c1e22).</summary>
        public static readonly Color ComboBack = OldDarkSkin.Input;

        /// <summary>The 1 px machined border of the closed box (#363a42).</summary>
        public static readonly Color ComboBorder = OldDarkSkin.BorderStrong;

        /// <summary>The width of the drop-button area at the right of the box.</summary>
        public const int ButtonWidth = 17;

        /// <summary>The item background: the input colour, or the selection colour for the highlighted item.</summary>
        public static Color ItemBack(bool selected)
        {
            return selected ? OldDarkSkin.Selection : ComboBack;
        }

        /// <summary>The text colour (the skin's text, or the legible disabled colour).</summary>
        public static Color ItemText(bool enabled)
        {
            return OldDarkSkinControls.TextForeColour(enabled);
        }

        /// <summary>
        /// The drop-button area inside the closed box: the right-hand <see cref="ButtonWidth"/> pixels, inset by the 1 px border.
        /// For a box too small for the button it is never larger than the box. Pure.
        /// </summary>
        public static Rectangle ButtonRectangle(Size box)
        {
            int width = Math.Max(0, Math.Min(ButtonWidth, box.Width - 2));
            int height = Math.Max(0, box.Height - 2);
            return new Rectangle(Math.Max(1, box.Width - 1 - width), 1, width, height);
        }

        /// <summary>
        /// Three points of a small down-pointing chevron, centred in the drop-button rectangle. Its half-width is a quarter of the
        /// button width (at least 2 px) and its height half of that, so it stays inside the button.
        /// </summary>
        public static Point[] ArrowPoints(Rectangle button)
        {
            int cx = button.X + button.Width / 2;
            int cy = button.Y + button.Height / 2;
            int half = Math.Max(2, button.Width / 4);
            int rise = Math.Max(1, half / 2);
            return new Point[]
            {
                new Point(cx - half, cy - rise),
                new Point(cx, cy + rise),
                new Point(cx + half, cy - rise)
            };
        }
    }

    /// <summary>
    /// A ComboBox that is painted entirely by the skin: the closed box (#2b2b2b, 1 px #505050 border, the selected text in the skin
    /// text colour, a small chevron at the right) and the list items. It keeps the ComboBox members the pages use (Items, SelectedIndex,
    /// SelectedItem, Text, DropDownStyle, SelectedIndexChanged), so a page swaps the type only.
    /// The closed state is drawn by OnPaint with UserPaint set, so the platform's native drop button is not drawn. Whether Mono honours
    /// UserPaint on a ComboBox is a CI question (the next run's game-mods capture). The fallback, if it does not, is a custom control
    /// that opens a dropdown on click; the members above are kept for that.
    /// </summary>
    public class DarkComboBox : ComboBox
    {
        private bool _hovered;

        public DarkComboBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
            DropDownStyle = ComboBoxStyle.DropDownList;
            FlatStyle = FlatStyle.Flat;
            DrawMode = DrawMode.OwnerDrawFixed;
            BackColor = DarkComboPalette.ComboBack;
            ForeColor = OldDarkSkin.Text;
            SelectedIndexChanged += OnStateChanged;
            EnabledChanged += OnStateChanged;
            GotFocus += OnStateChanged;
            LostFocus += OnStateChanged;
            MouseEnter += delegate { _hovered = true; Invalidate(); };
            MouseLeave += delegate { _hovered = false; Invalidate(); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (e == null || e.Graphics == null)
            {
                return;
            }

            Graphics g = e.Graphics;
            Rectangle client = ClientRectangle;
            if (client.Width <= 0 || client.Height <= 0)
            {
                return;
            }

            Color behind = Parent != null && Parent.BackColor.A == 255 ? Parent.BackColor : OldDarkSkin.Panel;
            using (SolidBrush bg = new SolidBrush(behind))
            {
                g.FillRectangle(bg, client);
            }

            Color fill = Enabled ? (_hovered ? OldDarkSkin.Hover : DarkComboPalette.ComboBack) : OldDarkSkin.Panel;
            Color stroke = Focused && Enabled ? OldDarkSkin.Accent : (_hovered && Enabled ? OldDarkSkin.TextSubtle : DarkComboPalette.ComboBorder);
            SkinShapes.Fill(g, client, 4, fill);
            SkinShapes.Outline(g, client, 4, stroke);

            Rectangle button = DarkComboPalette.ButtonRectangle(client.Size);
            Point[] arrow = DarkComboPalette.ArrowPoints(new Rectangle(button.X - 2, button.Y, button.Width, button.Height));
            var prev = g.SmoothingMode;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            try
            {
                Color arrowColor = !Enabled ? OldDarkSkin.Disabled : (_hovered || Focused ? OldDarkSkin.Text : OldDarkSkin.TextMuted);
                using (Pen chevron = new Pen(arrowColor, 1.5F))
                {
                    g.DrawLines(chevron, arrow);
                }
            }
            finally
            {
                g.SmoothingMode = prev;
            }

            string text = SelectedItem == null ? string.Empty : GetItemText(SelectedItem);
            bool placeholder = string.Equals(text, "Select...", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "<All Categories>", StringComparison.OrdinalIgnoreCase);
            Color textColor = !Enabled ? OldDarkSkin.Disabled : (placeholder ? OldDarkSkin.TextMuted : OldDarkSkin.Text);
            Rectangle textArea = new Rectangle(client.X + 8, client.Y, Math.Max(0, button.X - client.X - 10), client.Height);
            TextRenderer.DrawText(g, text, Font, textArea, textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e == null)
            {
                return;
            }

            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush back = new SolidBrush(DarkComboPalette.ItemBack(selected)))
            {
                e.Graphics.FillRectangle(back, e.Bounds);
            }

            string text = e.Index >= 0 && e.Index < Items.Count ? GetItemText(Items[e.Index]) : string.Empty;
            TextRenderer.DrawText(e.Graphics, text, Font, e.Bounds, DarkComboPalette.ItemText(Enabled),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }

        private void OnStateChanged(object sender, EventArgs e)
        {
            Invalidate();
        }
    }
}

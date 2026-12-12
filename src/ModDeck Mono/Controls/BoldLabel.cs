using System;
using System.Drawing;
using System.Windows.Forms;

namespace ArisenStudio.Controls
{
    /// <summary>
    /// A Label whose text is bold on every builder. Where GDI+ applies a real bold face (AppFonts.BoldPath), it draws like a Label with the
    /// bold font. Where it does not (CI run 45: no bold was drawn for either family), it draws the text twice, the second copy 1 px to the
    /// right, which makes the strokes heavier. Same members as Label, so a page swaps the type and keeps its Font assignments.
    /// </summary>
    public class BoldLabel : Label
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            if (!AppFonts.FakeBoldNeeded || e == null || e.Graphics == null)
            {
                base.OnPaint(e);
                return;
            }

            // CI run 47: calling base.OnPaint and then drawing a top-left copy drew the text twice at different places whenever the label
            // was taller than its text (headings were doubled). In fake mode the label paints its own text, twice, with the alignment of
            // TextAlign: the second copy 1 px to the right makes the strokes heavier. (Background was painted by OnPaintBackground.)
            if (string.IsNullOrEmpty(Text))
            {
                return;
            }

            Rectangle area = ClientRectangle;
            area.Width = Math.Max(1, area.Width - 1);
            TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak;
            switch (TextAlign)
            {
                case ContentAlignment.TopCenter: flags |= TextFormatFlags.HorizontalCenter | TextFormatFlags.Top; break;
                case ContentAlignment.TopRight: flags |= TextFormatFlags.Right | TextFormatFlags.Top; break;
                case ContentAlignment.MiddleLeft: flags |= TextFormatFlags.Left | TextFormatFlags.VerticalCenter; break;
                case ContentAlignment.MiddleCenter: flags |= TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter; break;
                case ContentAlignment.MiddleRight: flags |= TextFormatFlags.Right | TextFormatFlags.VerticalCenter; break;
                case ContentAlignment.BottomLeft: flags |= TextFormatFlags.Left | TextFormatFlags.Bottom; break;
                case ContentAlignment.BottomCenter: flags |= TextFormatFlags.HorizontalCenter | TextFormatFlags.Bottom; break;
                case ContentAlignment.BottomRight: flags |= TextFormatFlags.Right | TextFormatFlags.Bottom; break;
                default: flags |= TextFormatFlags.Left | TextFormatFlags.Top; break;
            }

            Color colour = Enabled ? ForeColor : OldDarkSkin.Disabled;
            TextRenderer.DrawText(e.Graphics, Text, Font, area, colour, flags);
            area.Offset(1, 0);
            TextRenderer.DrawText(e.Graphics, Text, Font, area, colour, flags);
        }
    }
}

using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace ArisenStudio.Controls
{
    /// <summary>
    /// Pure rules of the dark date filter: the text shown and the text read back. The format is the old one (MM/dd/yyyy, the
    /// Designer's DisplayFormat on the Downloads, Installed Files and PKG Store date fields), and an unchecked field shows
    /// "Select..." (the old NullValuePrompt). Checked by Tests/SelfCheck/DarkDatePickerChecks.cs.
    /// </summary>
    public static class DarkDatePickerRules
    {
        public const string DisplayFormat = "MM/dd/yyyy";
        public const string NullText = "Select...";

        /// <summary>The text of the field: the date in the display format when checked, otherwise the null prompt.</summary>
        public static string Display(bool isChecked, DateTime value)
        {
            return isChecked ? value.ToString(DisplayFormat, CultureInfo.InvariantCulture) : NullText;
        }

        /// <summary>True when the text is a date in the display format (for example 11/28/2026). Other text is refused.</summary>
        public static bool TryParse(string text, out DateTime value)
        {
            value = DateTime.MinValue;
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }
            return DateTime.TryParseExact(text.Trim(), DisplayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out value);
        }
    }

    /// <summary>
    /// The date filter field: a dark owner-drawn box with a check box, the date text, a calendar button (opens a
    /// <see cref="MonthCalendar"/> in a drop-down) and a clear button. Nothing native is drawn except the calendar in the
    /// drop-down, so the skin reaches every part (the native DateTimePicker is not skinnable on Mono, CI run 23).
    /// Members used by the list pages: Checked, Value, ValueChanged, ShowCheckBox. The text is always MM/dd/yyyy.
    /// </summary>
    public class DarkDatePicker : Control
    {
        private const int ButtonWidth = 22;
        private const int CheckSize = 14;
        private static readonly Color NullTextColour = OldDarkSkin.TextMuted;

        private bool showCheckBox = true;
        private bool isChecked;
        private DateTime value = DateTime.Today;

        public DarkDatePicker()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = DarkComboPalette.ComboBack;
            ForeColor = OldDarkSkin.Text;
            TabStop = true;
            Height = 26;
        }

        /// <summary>Raised when the checked state or the date changes.</summary>
        public event EventHandler ValueChanged;

        /// <summary>Whether the check box is shown. When it is off, the field is always checked (as a plain date).</summary>
        public bool ShowCheckBox
        {
            get { return showCheckBox; }
            set
            {
                showCheckBox = value;
                Invalidate();
            }
        }

        /// <summary>True when the date filter is on (the old DateEdit had a value; unchecked is "Select...").</summary>
        public bool Checked
        {
            get { return isChecked; }
            set { SetState(value, this.value); }
        }

        /// <summary>The date. Read by the filters only while <see cref="Checked"/> is true.</summary>
        public DateTime Value
        {
            get { return value; }
            set { SetState(isChecked, value); }
        }

        private void SetState(bool newChecked, DateTime newValue)
        {
            if (newChecked == isChecked && newValue == value)
            {
                return;
            }
            isChecked = newChecked;
            value = newValue;
            Invalidate();
            EventHandler handler = ValueChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private Rectangle CheckRectangle
        {
            get
            {
                return new Rectangle(6, (ClientSize.Height - CheckSize) / 2, CheckSize, CheckSize);
            }
        }

        private Rectangle ClearRectangle
        {
            get { return new Rectangle(ClientSize.Width - ButtonWidth, 0, ButtonWidth, ClientSize.Height); }
        }

        private Rectangle CalendarRectangle
        {
            get { return new Rectangle(ClientSize.Width - 2 * ButtonWidth, 0, ButtonWidth, ClientSize.Height); }
        }

        private Rectangle TextRectangle
        {
            get
            {
                int left = ShowCheckBox ? CheckRectangle.Right + 6 : 6;
                return new Rectangle(left, 0, Math.Max(0, CalendarRectangle.Left - left - 2), ClientSize.Height);
            }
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

            SkinShapes.Fill(g, client, 4, DarkComboPalette.ComboBack);
            SkinShapes.Outline(g, client, 4, Focused ? OldDarkSkin.Accent : DarkComboPalette.ComboBorder);
            using (Pen line = new Pen(OldDarkSkin.Border))
            {
                g.DrawLine(line, CalendarRectangle.Left, 4, CalendarRectangle.Left, client.Height - 5);

                if (ShowCheckBox)
                {
                    Rectangle box = CheckRectangle;
                    SkinShapes.Fill(g, box, 3, isChecked ? OldDarkSkin.Accent : OldDarkSkin.Panel);
                    SkinShapes.Outline(g, box, 3, isChecked ? OldDarkSkin.Accent : DarkComboPalette.ComboBorder);
                    if (isChecked)
                    {
                        using (Pen mark = new Pen(OldDarkSkin.AccentInk, 2F))
                        {
                            g.DrawLines(mark, new Point[]
                            {
                                new Point(box.Left + 3, box.Top + box.Height / 2),
                                new Point(box.Left + box.Width / 2 - 1, box.Bottom - 4),
                                new Point(box.Right - 3, box.Top + 3)
                            });
                        }
                    }
                }

                Color text = isChecked && Enabled ? OldDarkSkin.Text : NullTextColour;
                TextRenderer.DrawText(g, DarkDatePickerRules.Display(isChecked, value), Font, TextRectangle, text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);

                DrawCalendarArrow(g, CalendarRectangle, line);
                DrawClearCross(g, ClearRectangle, line);
            }
        }

        private static void DrawCalendarArrow(Graphics g, Rectangle button, Pen line)
        {
            int cx = button.Left + button.Width / 2;
            int cy = button.Top + button.Height / 2;
            using (SolidBrush brush = new SolidBrush(OldDarkSkin.Text))
            {
                g.FillPolygon(brush, new Point[]
                {
                    new Point(cx - 4, cy - 2),
                    new Point(cx + 4, cy - 2),
                    new Point(cx, cy + 3)
                });
            }
        }

        private static void DrawClearCross(Graphics g, Rectangle button, Pen line)
        {
            int cx = button.Left + button.Width / 2;
            int cy = button.Top + button.Height / 2;
            using (Pen cross = new Pen(OldDarkSkin.Text, 1.5F))
            {
                g.DrawLine(cross, cx - 4, cy - 4, cx + 4, cy + 4);
                g.DrawLine(cross, cx + 4, cy - 4, cx - 4, cy + 4);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled || e.Button != MouseButtons.Left)
            {
                return;
            }
            Focus();
            if (ShowCheckBox && CheckRectangle.Contains(e.Location))
            {
                SetState(!isChecked, value);
            }
            else if (ClearRectangle.Contains(e.Location))
            {
                SetState(false, value);
            }
            else
            {
                OpenCalendar();
            }
        }

        // The calendar opens in a drop-down under the field; picking a day checks the field and sets the date.
        private void OpenCalendar()
        {
            ToolStripDropDown drop = new ToolStripDropDown();
            MonthCalendar calendar = new MonthCalendar();
            calendar.MaxSelectionCount = 1;
            calendar.SetDate(value);
            calendar.DateSelected += delegate (object sender, DateRangeEventArgs e)
            {
                SetState(true, e.Start.Date);
                drop.Close();
            };
            ToolStripControlHost host = new ToolStripControlHost(calendar);
            host.Margin = Padding.Empty;
            host.Padding = Padding.Empty;
            drop.Items.Add(host);
            drop.Closed += delegate { drop.Dispose(); };
            drop.Show(this, new Point(0, Height));
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }
    }
}

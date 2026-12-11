using System;
using System.Drawing;
using System.Windows.Forms;

namespace ArisenStudio.Controls
{
    /// <summary>
    /// The value and pixel mapping of <see cref="DarkTrackBar"/>. Pure, checked by Tests/SelfCheck/VisualWaveA1Checks.cs.
    /// </summary>
    public static class DarkTrackGeometry
    {
        /// <summary>The value clamped to the range. A range whose maximum is not above its minimum gives the minimum.</summary>
        public static int Clamp(int value, int minimum, int maximum)
        {
            if (maximum <= minimum)
            {
                return minimum;
            }
            return Math.Max(minimum, Math.Min(value, maximum));
        }

        /// <summary>The x of the thumb centre for a value on a track that starts at trackLeft and is trackWidth wide. Pure.</summary>
        public static int ThumbCentre(int value, int minimum, int maximum, int trackLeft, int trackWidth)
        {
            if (maximum <= minimum || trackWidth <= 0)
            {
                return trackLeft;
            }
            int clamped = Clamp(value, minimum, maximum);
            long offset = (long)(clamped - minimum) * trackWidth / (maximum - minimum);
            return trackLeft + (int)offset;
        }

        /// <summary>The value under a pixel x on the track (rounded, clamped to the range). Pure.</summary>
        public static int ValueAt(int x, int minimum, int maximum, int trackLeft, int trackWidth)
        {
            if (maximum <= minimum || trackWidth <= 0)
            {
                return minimum;
            }
            long position = Math.Max(0, Math.Min(x - trackLeft, trackWidth));
            long scaled = position * (maximum - minimum);
            long value = minimum + (scaled + trackWidth / 2) / trackWidth;
            return (int)Math.Max(minimum, Math.Min(value, maximum));
        }
    }

    /// <summary>
    /// A horizontal slider painted entirely by the skin: a flat dark track (#2b2b2b) with a 2 px #505050 groove and a rectangular
    /// thumb in the skin accent (#0078d7), or grey when disabled. Mouse drag and click, and the arrow, Home, End, Page keys move it.
    /// It has the TrackBar members the Xbox Console Manager uses (Minimum, Maximum, Value, SmallChange, LargeChange, TickFrequency
    /// (stored, not drawn), ValueChanged), so a page swaps the type only. There is no native thumb.
    /// </summary>
    public class DarkTrackBar : Control
    {
        private const int ThumbWidth = 10;
        private const int ThumbHeight = 18;

        private int _minimum;
        private int _maximum = 10;
        private int _value;
        private int _smallChange = 1;
        private int _largeChange = 5;
        private int _tickFrequency = 1;
        private bool _dragging;

        public DarkTrackBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
            TabStop = true;
            BackColor = DarkComboPalette.ComboBack;
            ForeColor = OldDarkSkin.Text;
            Height = ThumbHeight + 6;
        }

        /// <summary>Raised when Value changes (by the user or by the property).</summary>
        public event EventHandler ValueChanged;

        public int Minimum
        {
            get { return _minimum; }
            set
            {
                _minimum = value;
                if (_maximum < _minimum) _maximum = _minimum;
                SetValueInternal(_value, false);
                Invalidate();
            }
        }

        public int Maximum
        {
            get { return _maximum; }
            set
            {
                _maximum = Math.Max(value, _minimum);
                SetValueInternal(_value, false);
                Invalidate();
            }
        }

        public int Value
        {
            get { return _value; }
            set { SetValueInternal(value, true); }
        }

        public int SmallChange
        {
            get { return _smallChange; }
            set { _smallChange = Math.Max(1, value); }
        }

        public int LargeChange
        {
            get { return _largeChange; }
            set { _largeChange = Math.Max(1, value); }
        }

        /// <summary>Stored for the host (TrackBar's property). The skin does not draw ticks.</summary>
        public int TickFrequency
        {
            get { return _tickFrequency; }
            set { _tickFrequency = Math.Max(1, value); }
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down
                || key == Keys.Home || key == Keys.End || key == Keys.PageUp || key == Keys.PageDown)
            {
                return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!Enabled)
            {
                return;
            }

            int target = _value;
            switch (e.KeyCode)
            {
                case Keys.Left:
                case Keys.Down:
                    target = _value - _smallChange;
                    break;
                case Keys.Right:
                case Keys.Up:
                    target = _value + _smallChange;
                    break;
                case Keys.PageDown:
                    target = _value - _largeChange;
                    break;
                case Keys.PageUp:
                    target = _value + _largeChange;
                    break;
                case Keys.Home:
                    target = _minimum;
                    break;
                case Keys.End:
                    target = _maximum;
                    break;
                default:
                    return;
            }

            SetValueInternal(target, true);
            e.Handled = true;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !Enabled)
            {
                return;
            }

            _dragging = true;
            Capture = true;
            if (CanFocus)
            {
                Focus();
            }
            SetValueFromPixel(e.X);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging)
            {
                SetValueFromPixel(e.X);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging)
            {
                _dragging = false;
                Capture = false;
            }
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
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

            using (SolidBrush back = new SolidBrush(BackColor))
            {
                g.FillRectangle(back, client);
            }

            int trackLeft = client.X + ThumbWidth / 2;
            int trackWidth = Math.Max(1, client.Width - ThumbWidth);
            int midY = client.Y + client.Height / 2;

            SkinShapes.Fill(g, new Rectangle(trackLeft, midY - 2, trackWidth, 4), 2, OldDarkSkin.Border);

            int centre = DarkTrackGeometry.ThumbCentre(_value, _minimum, _maximum, trackLeft, trackWidth);
            int filledWidth = Math.Max(0, centre - trackLeft);
            if (filledWidth > 0)
            {
                SkinShapes.Fill(g, new Rectangle(trackLeft, midY - 2, filledWidth, 4), 2, Enabled ? OldDarkSkin.Accent : OldDarkSkin.Disabled);
            }

            Rectangle thumb = new Rectangle(centre - ThumbWidth / 2, midY - ThumbHeight / 2, ThumbWidth, ThumbHeight);
            SkinShapes.Fill(g, thumb, 3, Enabled ? OldDarkSkin.Accent : OldDarkSkin.Disabled);

            if (Focused)
            {
                using (Pen focus = new Pen(OldDarkSkin.Text))
                {
                    focus.DashStyle = System.Drawing.Drawing2D.DashStyle.Dot;
                    g.DrawRectangle(focus, client.X, client.Y, client.Width - 1, client.Height - 1);
                }
            }
        }

        private void SetValueFromPixel(int x)
        {
            int trackLeft = ClientRectangle.X + ThumbWidth / 2;
            int trackWidth = Math.Max(1, ClientRectangle.Width - ThumbWidth);
            SetValueInternal(DarkTrackGeometry.ValueAt(x, _minimum, _maximum, trackLeft, trackWidth), true);
        }

        private void SetValueInternal(int value, bool raise)
        {
            int next = DarkTrackGeometry.Clamp(value, _minimum, _maximum);
            if (next == _value)
            {
                return;
            }

            _value = next;
            Invalidate();
            if (raise)
            {
                EventHandler handler = ValueChanged;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            }
        }
    }
}

using System;
using System.Drawing;
using System.Windows.Forms;

namespace ArisenStudio.Controls
{
    /// <summary>
    /// Thumb geometry of a scrollbar, as plain numbers, so it can be checked without a window. The track is trackLength pixels
    /// long; the values run from minimum to maximum; largeChange is the visible page (the same meaning as ScrollBar.LargeChange).
    /// The last reachable value is maximum - page + 1, as in WinForms.
    /// </summary>
    internal static class DarkScrollGeometry
    {
        public static void Thumb(int trackLength, int minimum, int maximum, int largeChange, int value, int minimumThumb,
            out int start, out int length)
        {
            start = 0;
            length = Math.Max(0, trackLength);
            if (trackLength <= 0)
            {
                return;
            }

            int span = Math.Max(1, maximum - minimum + 1);
            int page = Math.Max(1, Math.Min(largeChange, span));
            if (span <= page)
            {
                return; // everything is visible: the thumb fills the track
            }

            length = (int)Math.Min(trackLength, Math.Max(minimumThumb, (long)trackLength * page / span));
            int travel = trackLength - length;
            int lastValue = maximum - page + 1;
            int range = lastValue - minimum;
            if (range <= 0 || travel <= 0)
            {
                start = 0;
                return;
            }

            int clamped = Math.Max(minimum, Math.Min(value, lastValue));
            start = (int)((long)(clamped - minimum) * travel / range);
        }

        /// <summary>The value a track position maps to (the inverse of Thumb's start), clamped to the scrollable range.</summary>
        public static int ValueAt(int trackLength, int minimum, int maximum, int largeChange, int position, int minimumThumb)
        {
            int span = Math.Max(1, maximum - minimum + 1);
            int page = Math.Max(1, Math.Min(largeChange, span));
            int lastValue = maximum - page + 1;
            if (lastValue <= minimum)
            {
                return minimum;
            }

            int start;
            int length;
            Thumb(trackLength, minimum, maximum, largeChange, minimum, minimumThumb, out start, out length);
            int travel = trackLength - length;
            if (travel <= 0)
            {
                return minimum;
            }

            int clampedPosition = Math.Max(0, Math.Min(position, travel));
            return minimum + (int)((long)clampedPosition * (lastValue - minimum) / travel);
        }
    }

    /// <summary>
    /// A thin dark vertical scrollbar drawn by the control itself (no native bar). The track is the skin's Window colour, the
    /// thumb ScrollThumb. Mouse: drag the thumb, click the track to jump one page. Raises Scroll after each change.
    /// Used by <see cref="DarkScrollPanel" />. The Windows scrollbars are dark (windows-readme-game-mods.png), and the native
    /// bars cannot be restyled from WinForms, so the dark look needs this control.
    /// </summary>
    public class DarkScrollBar : Control
    {
        private const int MinimumThumb = 24;
        private int _minimum;
        private int _maximum = 100;
        private int _largeChange = 10;
        private int _value;
        private bool _dragging;
        private int _dragOffset;

        public DarkScrollBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
            Width = 12;
            TabStop = false;
        }

        /// <summary>Raised after the value changes by the user or by the Value property.</summary>
        public event EventHandler Scroll;

        public int Minimum
        {
            get { return _minimum; }
            set { _minimum = value; _maximum = Math.Max(_maximum, _minimum); Clamp(); }
        }

        public int Maximum
        {
            get { return _maximum; }
            set { _maximum = Math.Max(value, _minimum); Clamp(); }
        }

        public int LargeChange
        {
            get { return _largeChange; }
            set { _largeChange = Math.Max(1, value); Invalidate(); }
        }

        public int Value
        {
            get { return _value; }
            set
            {
                int next = Math.Max(_minimum, Math.Min(value, Math.Max(_minimum, _maximum - _largeChange + 1)));
                if (next != _value)
                {
                    _value = next;
                    Invalidate();
                    OnScroll();
                }
            }
        }

        /// <summary>True when there is something to scroll (the thumb is shorter than the track).</summary>
        public bool CanScroll
        {
            get { return _maximum - _minimum + 1 > _largeChange; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color track = OldDarkSkin.Enabled ? (Parent != null && Parent.BackColor.A == 255 ? Parent.BackColor : OldDarkSkin.Window) : SystemColors.ScrollBar;
            Color thumb = OldDarkSkin.Enabled ? (_dragging ? OldDarkSkin.ScrollThumbHover : OldDarkSkin.ScrollThumb) : SystemColors.ControlDark;

            using (SolidBrush trackBrush = new SolidBrush(track))
            {
                e.Graphics.FillRectangle(trackBrush, ClientRectangle);
            }

            if (!CanScroll)
            {
                return;
            }

            Rectangle bar = ThumbRectangle();
            SkinShapes.Fill(e.Graphics, bar, 3, thumb);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !CanScroll)
            {
                return;
            }

            Rectangle thumb = ThumbRectangle();
            if (thumb.Contains(e.Location))
            {
                _dragging = true;
                _dragOffset = e.Y - thumb.Y;
                Capture = true;
                return;
            }

            // A click on the track moves one page towards the click.
            int step = e.Y < thumb.Y ? -_largeChange : _largeChange;
            Value = _value + step;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_dragging)
            {
                return;
            }

            int track = Math.Max(1, ClientRectangle.Height);
            int minimumThumb = Math.Min(MinimumThumb, track);
            int position = e.Y - _dragOffset;
            Value = DarkScrollGeometry.ValueAt(track, _minimum, _maximum, _largeChange, position, minimumThumb);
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

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Invalidate();
        }

        private Rectangle ThumbRectangle()
        {
            int track = ClientRectangle.Height;
            int start;
            int length;
            DarkScrollGeometry.Thumb(track, _minimum, _maximum, _largeChange, _value, Math.Min(MinimumThumb, track), out start, out length);
            return new Rectangle(ClientRectangle.X + 2, ClientRectangle.Y + start, Math.Max(1, ClientRectangle.Width - 4), Math.Max(1, length));
        }

        private void Clamp()
        {
            Value = _value;
            Invalidate();
        }

        private void OnScroll()
        {
            EventHandler handler = Scroll;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }
    }
}

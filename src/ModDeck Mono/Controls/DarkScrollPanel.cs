using System;
using System.Drawing;
using System.Windows.Forms;

namespace ArisenStudio.Controls
{
    /// <summary>
    /// A scrolling container with the dark owner-drawn <see cref="DarkScrollBar" /> instead of the native bars. Add the controls
    /// to <see cref="Content" />; the content is laid out at its own positions and moves up and down under the bar when it is
    /// taller than the panel. The bar is hidden when everything fits. The mouse wheel scrolls while the pointer is over the panel.
    /// Use it for text blocks (dashboard news, announcements, change log) and any column that needs a dark scrollbar.
    /// </summary>
    public class DarkScrollPanel : System.Windows.Forms.Panel
    {
        private readonly DarkScrollBar _bar;
        private readonly System.Windows.Forms.Panel _content;
        private int _smallStep = 24;

        public DarkScrollPanel()
        {
            AutoScroll = false;
            _content = new System.Windows.Forms.Panel { Location = new Point(0, 0), Size = new Size(0, 0), TabStop = false };
            _bar = new DarkScrollBar { Visible = false, TabStop = false };
            _bar.Scroll += OnBarScroll;

            Controls.Add(_content);
            Controls.Add(_bar);

            _content.ControlAdded += OnChildrenChanged;
            _content.ControlRemoved += OnChildrenChanged;
            _content.Resize += OnContentChanged;
        }

        /// <summary>The panel that holds the controls to scroll. Add controls here, at their own positions (Top is the offset from the top of the content).</summary>
        public System.Windows.Forms.Panel Content
        {
            get { return _content; }
        }

        /// <summary>How far one wheel notch or arrow step moves, in pixels. Default 24.</summary>
        public int SmallStep
        {
            get { return _smallStep; }
            set { _smallStep = Math.Max(1, value); }
        }

        /// <summary>The scrolled offset in pixels from the top of the content.</summary>
        public int ScrollOffset
        {
            get { return _bar.Value; }
            set { _bar.Value = value; }
        }

        /// <summary>The bar's width in pixels when it is shown.</summary>
        public int BarWidth
        {
            get { return _bar.Width; }
        }

        /// <summary>Recomputes content bounds and scrollbar visibility after children are repositioned or resized.</summary>
        public void RefreshLayout()
        {
            UpdateLayout();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateLayout();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ApplyWheel(e);
        }

        // One wheel step scrolls the content by SmallStep per notch. Nothing happens when there is nothing to scroll.
        private void ApplyWheel(MouseEventArgs e)
        {
            if (!_bar.Visible || e.Delta == 0)
            {
                return;
            }

            int notches = e.Delta / 120;
            if (notches == 0)
            {
                notches = e.Delta > 0 ? 1 : -1;
            }

            ScrollOffset = ScrollOffset - notches * _smallStep;
        }

        // The wheel goes to the control under the pointer in the children (a text box, a label, a nested panel). Each child
        // forwards its wheel events here, so the content scrolls wherever the pointer is over it. Children added later are
        // hooked when they are added; a grandchild added later to a nested panel is not hooked (the host adds controls first).
        private void HookWheel(Control control)
        {
            control.MouseWheel -= OnChildWheel;
            control.MouseWheel += OnChildWheel;
            foreach (Control child in control.Controls)
            {
                HookWheel(child);
            }
        }

        private void OnChildWheel(object sender, MouseEventArgs e)
        {
            ApplyWheel(e);
        }

        private void OnContentChanged(object sender, EventArgs e)
        {
            UpdateLayout();
        }

        private void OnChildrenChanged(object sender, ControlEventArgs e)
        {
            if (e.Control != null)
            {
                HookWheel(e.Control);
            }

            UpdateLayout();
        }

        private void OnBarScroll(object sender, EventArgs e)
        {
            _content.Top = -_bar.Value;
        }

        private void UpdateLayout()
        {
            int viewHeight = Math.Max(0, ClientSize.Height);
            int contentHeight = 0;
            foreach (Control child in _content.Controls)
            {
                contentHeight = Math.Max(contentHeight, child.Bottom);
            }

            bool needBar = contentHeight > viewHeight;
            int barWidth = 12;
            int viewWidth = Math.Max(0, ClientSize.Width - (needBar ? barWidth : 0));

            _bar.Visible = needBar;
            _bar.Bounds = needBar
                ? new Rectangle(ClientSize.Width - barWidth, 0, barWidth, viewHeight)
                : Rectangle.Empty;
            _bar.Minimum = 0;
            _bar.Maximum = Math.Max(contentHeight, viewHeight);
            _bar.LargeChange = Math.Max(1, viewHeight);

            int maxOffset = Math.Max(0, contentHeight - viewHeight);
            if (!needBar && _bar.Value != 0)
            {
                _bar.Value = 0;
            }
            else if (_bar.Value > maxOffset)
            {
                _bar.Value = maxOffset;
            }

            int offset = _bar.Value;
            int height = Math.Max(contentHeight, viewHeight);
            _content.Bounds = new Rectangle(0, -offset, viewWidth, height);
        }
    }
}

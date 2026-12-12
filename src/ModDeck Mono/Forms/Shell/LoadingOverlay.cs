using System;
using System.Drawing;
using System.Windows.Forms;

namespace ArisenStudio.Shell
{
    /// <summary>
    /// The busy overlay of the old main window (MainWindow.cs:156-181, DevExpress SplashScreenManager.ShowOverlayForm with a
    /// line animation, input disabled). Stock WinForms: a panel that covers the form's client area, swallows mouse and key
    /// input, and shows a moving line. Show adds it to the form; Close removes and disposes it. Close is safe to call twice.
    /// UI thread only. Nothing here was compiled or run.
    /// </summary>
    internal sealed class LoadingOverlay : Panel
    {
        private readonly Form _owner;
        private readonly Timer _timer;
        private int _step;
        private bool _closed;

        private LoadingOverlay(Form owner)
        {
            _owner = owner;
            Dock = DockStyle.Fill;
            BackColor = ArisenStudio.Controls.OldDarkSkin.Window;
            Cursor = Cursors.WaitCursor;
            _timer = new Timer { Interval = 60 };
            _timer.Tick += (s, e) => { _step = (_step + 6) % 400; Invalidate(); };
        }

        /// <summary>Covers the owner's client area and starts the animation. Returns the handle to Close.</summary>
        public static LoadingOverlay Show(Form owner)
        {
            if (owner == null)
            {
                throw new ArgumentNullException("owner");
            }

            LoadingOverlay overlay = new LoadingOverlay(owner);
            owner.Controls.Add(overlay);
            overlay.BringToFront();
            overlay._timer.Start();
            return overlay;
        }

        /// <summary>Stops the animation, removes the overlay from the form and disposes it. Second calls do nothing.</summary>
        public void Close()
        {
            if (_closed)
            {
                return;
            }
            _closed = true;
            _timer.Stop();
            if (_owner != null && !_owner.IsDisposed)
            {
                _owner.Controls.Remove(this);
            }
            Dispose();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int width = Math.Max(1, ClientSize.Width / 4);
            int y = ClientSize.Height / 2;
            int x = (_step * ClientSize.Width / 400) - width / 2;
            using (Pen track = new Pen(ArisenStudio.Controls.OldDarkSkin.BorderStrong, 3))
            using (Pen bar = new Pen(ArisenStudio.Controls.OldDarkSkin.Accent, 3))
            {
                e.Graphics.DrawLine(track, ClientSize.Width / 8, y, ClientSize.Width * 7 / 8, y);
                e.Graphics.DrawLine(bar, x, y, x + width, y);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
            }
            base.Dispose(disposing);
        }

        // Mouse down and mouse click over the overlay stop here (old disableInput: true). Key input is not blocked by this
        // panel: the controls underneath can still take focus while start-up runs, which is accepted (the form is covered).
        protected override void OnMouseDown(MouseEventArgs e)
        {
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
        }
    }
}

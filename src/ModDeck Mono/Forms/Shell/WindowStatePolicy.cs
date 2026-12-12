using System;
using System.Drawing;
using System.Windows.Forms;

namespace ArisenStudio.Shell
{
    /// <summary>
    /// Decides the window state the shell restores at start-up and the state it saves at close. Pure: it reads no screen,
    /// no file and no form. The caller passes the saved state, the saved bounds (if any) and the working area of every
    /// screen. Old app: MainWindow.cs:199 restores Settings.WindowState when the window loads; MainWindow.cs:248-255 saves
    /// Normal for Normal or Minimized and Maximized for anything else. The old app saved no bounds, so the port saves none.
    /// </summary>
    internal static class WindowStatePolicy
    {
        /// <summary>Least overlap with one working area, in pixels, that keeps saved bounds usable (the title bar stays reachable).</summary>
        internal const int MinVisibleWidth = 100;

        /// <summary>Least overlap with one working area, in pixels, that keeps saved bounds usable.</summary>
        internal const int MinVisibleHeight = 50;

        /// <summary>Saved bounds narrower than this are ignored and the default size is used.</summary>
        internal const int MinBoundsWidth = 200;

        /// <summary>Saved bounds shorter than this are ignored and the default size is used.</summary>
        internal const int MinBoundsHeight = 150;

        /// <summary>
        /// The value to save for the window's current state. Only Maximized is saved as Maximized. Normal and Minimized are
        /// both saved as Normal, as the old app did (MainWindow.cs:248-255), so a minimized window never stores Minimized.
        /// </summary>
        public static FormWindowState StateToSave(FormWindowState current)
        {
            return current == FormWindowState.Maximized ? FormWindowState.Maximized : FormWindowState.Normal;
        }

        /// <summary>
        /// Decides what to apply at start-up. savedState is the saved value, or null when there are no settings.
        /// savedBounds is null when no bounds were saved. workingAreas holds the working area of each screen; null or
        /// empty means no usable screen. Rules: Maximized stays Maximized; Normal stays Normal; Minimized and any unknown
        /// number become Normal; null becomes Normal. Saved bounds are applied only when they are usable on a screen,
        /// otherwise Bounds is null and the form keeps its default size and position.
        /// </summary>
        public static WindowRestoreDecision Decide(FormWindowState? savedState, Rectangle? savedBounds, Rectangle[] workingAreas)
        {
            FormWindowState state;
            string reason;
            if (!savedState.HasValue)
            {
                state = FormWindowState.Normal;
                reason = "no saved state, normal window";
            }
            else if (savedState.Value == FormWindowState.Maximized)
            {
                state = FormWindowState.Maximized;
                reason = "saved state is maximized";
            }
            else if (savedState.Value == FormWindowState.Normal)
            {
                state = FormWindowState.Normal;
                reason = "saved state is normal";
            }
            else
            {
                state = FormWindowState.Normal;
                reason = "saved state " + savedState.Value.ToString() + " is not restored, normal window";
            }

            Rectangle? bounds = null;
            if (savedBounds.HasValue)
            {
                if (IsUsable(savedBounds.Value, workingAreas))
                {
                    bounds = savedBounds;
                }
                else
                {
                    reason = reason + "; saved bounds are off-screen or too small, default size used";
                }
            }

            return new WindowRestoreDecision(state, bounds, reason);
        }

        /// <summary>
        /// True when the bounds are at least MinBoundsWidth by MinBoundsHeight and overlap one working area by at least
        /// MinVisibleWidth by MinVisibleHeight. False when workingAreas is null or empty.
        /// </summary>
        public static bool IsUsable(Rectangle bounds, Rectangle[] workingAreas)
        {
            if (workingAreas == null || bounds.Width < MinBoundsWidth || bounds.Height < MinBoundsHeight)
            {
                return false;
            }

            foreach (Rectangle area in workingAreas)
            {
                Rectangle overlap = Rectangle.Intersect(bounds, area);
                if (overlap.Width >= MinVisibleWidth && overlap.Height >= MinVisibleHeight)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// What the shell applies at start-up. Bounds is null when the form keeps its default size and position. The caller
    /// sets Bounds (when it has a value) before State. State is never Minimized.
    /// </summary>
    internal sealed class WindowRestoreDecision
    {
        public WindowRestoreDecision(FormWindowState state, Rectangle? bounds, string reason)
        {
            State = state;
            Bounds = bounds;
            Reason = reason;
        }

        /// <summary>Normal or Maximized. Never Minimized.</summary>
        public FormWindowState State { get; private set; }

        /// <summary>Bounds to apply before State, or null.</summary>
        public Rectangle? Bounds { get; private set; }

        /// <summary>One line for the log and the self-check output.</summary>
        public string Reason { get; private set; }
    }
}

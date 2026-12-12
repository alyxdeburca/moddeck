using System;
using System.Drawing;

namespace ArisenStudio.Shell
{
    /// <summary>
    /// Fits the shell window's default size and minimum size to one working area. Pure: it reads no screen, no system
    /// metric and no form. The caller passes the working area and the window chrome (borders and title bar).
    /// Old app: MainWindow.Designer.cs:14581 ClientSize 1654x876, :14599 MinimumSize 1300x700, :14602 StartPosition
    /// CenterScreen. The port's ShellForm.cs:42 used 1280x800 with no minimum. A 1300 pixel minimum is wider than a
    /// 1280 pixel display, so the minimum is clamped to the working area and the window is never clipped.
    /// </summary>
    internal static class WindowSizeDefaults
    {
        /// <summary>Old MainWindow.Designer.cs:14581 ClientSize.</summary>
        internal static readonly Size OldClientSize = new Size(1654, 876);

        /// <summary>Old MainWindow.Designer.cs:14599 MinimumSize. Form.MinimumSize is a window size, borders included.</summary>
        internal static readonly Size OldMinimumSize = new Size(1300, 700);

        /// <summary>
        /// The client size for a default window: desiredClient, reduced so that the whole window (client size plus chrome)
        /// fits inside workArea. chrome is the window size minus the client size. Each side is at least 1. When workArea
        /// is empty (no usable screen), desiredClient is returned unchanged.
        /// </summary>
        public static Size FitClientSize(Size desiredClient, Rectangle workArea, Size chrome)
        {
            if (workArea.Width <= 0 || workArea.Height <= 0)
            {
                return desiredClient;
            }

            int width = Math.Min(desiredClient.Width, workArea.Width - chrome.Width);
            int height = Math.Min(desiredClient.Height, workArea.Height - chrome.Height);
            return new Size(Math.Max(1, width), Math.Max(1, height));
        }

        /// <summary>
        /// The minimum window size: minimumWindow, reduced to the working area on each axis, and at least 1. No chrome is
        /// subtracted because Form.MinimumSize is already a window size. When workArea is empty, minimumWindow is returned
        /// unchanged.
        /// </summary>
        public static Size FitMinimumSize(Size minimumWindow, Rectangle workArea)
        {
            if (workArea.Width <= 0 || workArea.Height <= 0)
            {
                return minimumWindow;
            }

            int width = Math.Max(1, Math.Min(minimumWindow.Width, workArea.Width));
            int height = Math.Max(1, Math.Min(minimumWindow.Height, workArea.Height));
            return new Size(width, height);
        }
    }
}

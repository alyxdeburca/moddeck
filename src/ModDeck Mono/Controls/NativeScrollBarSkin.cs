using System;
using System.Reflection;
using System.Windows.Forms;

namespace ArisenStudio.Controls
{
    /// <summary>
    /// Option 1 for the light native scrollbars of ListView and TreeView: the inner ScrollBar controls are private fields of the
    /// control, so this finds every ScrollBar-typed field (walking the base classes, declared fields only) and recolours the bar.
    /// UNVERIFIED on Mono 6.12: the field names are not known offline. When no field is found, or the theme engine ignores the
    /// colours, nothing changes and the stock bar stays. Never throws. Returns how many bars were found.
    /// </summary>
    internal static class NativeScrollBarSkin
    {
        // Counters for the CI capture log (read with Describe). Cumulative for the process; written only on the UI thread.
        private static int _controlsSeen;
        private static int _barsFound;
        private static int _lastControlBars;

        /// <summary>Controls passed to TryRecolour so far.</summary>
        public static int ControlsSeen { get { return _controlsSeen; } }

        /// <summary>ScrollBar fields found and recoloured so far, over all controls.</summary>
        public static int BarsFound { get { return _barsFound; } }

        /// <summary>The number of bars found on the last control passed to TryRecolour.</summary>
        public static int LastControlBars { get { return _lastControlBars; } }

        /// <summary>One line for a capture log: "NativeScrollBarSkin: controls N, bars found M, last control K". Never throws.</summary>
        public static string Describe()
        {
            return "NativeScrollBarSkin: controls " + _controlsSeen + ", bars found " + _barsFound + ", last control " + _lastControlBars;
        }

        public static int TryRecolour(Control control)
        {
            if (control == null)
            {
                return 0;
            }

            _controlsSeen++;
            int found = 0;

            try
            {
                for (Type type = control.GetType(); type != null && type != typeof(Control); type = type.BaseType)
                {
                    FieldInfo[] fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                    foreach (FieldInfo field in fields)
                    {
                        if (!typeof(ScrollBar).IsAssignableFrom(field.FieldType))
                        {
                            continue;
                        }

                        ScrollBar bar = field.GetValue(control) as ScrollBar;
                        if (bar == null)
                        {
                            continue;
                        }

                        bar.BackColor = OldDarkSkin.Window;
                        bar.ForeColor = OldDarkSkin.ScrollThumb;
                        found++;
                    }
                }
            }
            catch (Exception)
            {
                // A control that hides its fields from reflection keeps the stock bars.
            }

            _lastControlBars = found;
            _barsFound += found;
            return found;
        }
    }
}

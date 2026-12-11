using System.Drawing;
using System.Windows.Forms;
using ArisenStudio.Controls;

namespace ArisenStudio.Forms.Dialogs.Details
{
    /// <summary>
    /// Metadata style of the details dialogs (G3, VISUAL-PLAN-20261128): the label above is muted (#808080) and regular,
    /// the value below is white and bold, as in windows-readme-mods-details.png. Applied on the dialog side to each
    /// <see cref="StatItem"/>, so the shared StatItem control keeps its own defaults for other callers.
    /// </summary>
    internal static class DetailStatStyle
    {
        /// <summary>Muted metadata label colour (#9e9f9a).</summary>
        public static readonly Color LabelColour = OldDarkSkin.TextMuted;

        /// <summary>
        /// Sets the label to <paramref name="labelFont"/> in the muted colour and the value to <paramref name="valueFont"/>
        /// in the skin text colour. A null item is ignored.
        /// </summary>
        public static void Apply(StatItem item, Font labelFont, Font valueFont)
        {
            if (item == null)
            {
                return;
            }

            if (labelFont != null)
            {
                item.LabelTitle.Font = labelFont;
            }
            item.LabelTitle.ForeColor = LabelColour;

            if (valueFont != null)
            {
                item.LabelValue.Font = valueFont;
            }
            item.LabelValue.ForeColor = OldDarkSkin.Enabled ? OldDarkSkin.Text : SystemColors.ControlText;
        }
    }
}

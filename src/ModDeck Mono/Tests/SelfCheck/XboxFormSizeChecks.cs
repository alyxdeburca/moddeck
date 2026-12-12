#if SELFCHECK
using System;
using System.Collections.Generic;
using System.Drawing;
using ArisenStudio.Forms.Tools.XBOX;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>Pure checks of the Xbox tool form sizes (old designer size x font height / 16), see XboxFormSize.</summary>
    internal static class XboxFormSizeChecks
    {
        /// <summary>Registers the pure size checks.</summary>
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("XboxFormSize.DesignFontKeepsSize", DesignFontKeepsSize));
            cases.Add(new SelfCheckCase("XboxFormSize.LargerFontScales", LargerFontScales));
            cases.Add(new SelfCheckCase("XboxFormSize.ZeroFontKeepsDesign", ZeroFontKeepsDesign));
            cases.Add(new SelfCheckCase("XboxFormSize.AtLeastKeepsContent", AtLeastKeepsContent));
        }

        // The Dashlaunch editor's old client is 452 x 345 at a 16 px font (DashlaunchEditor.Designer.cs:264).
        private static void DesignFontKeepsSize()
        {
            SelfCheckAssert.Equal(452, XboxFormSize.Scale(452, 16), "452 at the design font stays 452");
            SelfCheckAssert.Equal(new Size(452, 345), XboxFormSize.Scale(452, 345, 16), "the Dashlaunch client at the design font");
        }

        private static void LargerFontScales()
        {
            SelfCheckAssert.Equal(565, XboxFormSize.Scale(452, 20), "452 at a 20 px font is 565");
            SelfCheckAssert.Equal(new Size(565, 431), XboxFormSize.Scale(452, 345, 20), "345 at a 20 px font rounds to 431");
        }

        private static void ZeroFontKeepsDesign()
        {
            SelfCheckAssert.Equal(360, XboxFormSize.Scale(360, 0), "a zero font height keeps the design value");
        }

        // A scaled size never drops below what the content needs (the neighbourhood editor and the HD key dialog).
        private static void AtLeastKeepsContent()
        {
            SelfCheckAssert.Equal(new Size(290, 120), XboxFormSize.AtLeast(new Size(290, 69), new Size(200, 120)), "the taller content wins the height");
            SelfCheckAssert.Equal(new Size(300, 69), XboxFormSize.AtLeast(new Size(290, 69), new Size(300, 40)), "the wider content wins the width");
        }
    }
}
#endif

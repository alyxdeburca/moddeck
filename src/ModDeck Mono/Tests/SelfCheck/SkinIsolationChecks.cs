#if SELFCHECK
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using ArisenStudio.Controls;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for the skin's isolation (Controls/Theme/OldDarkSkin.cs): a control that fails must not stop its siblings from being
    /// themed or restored. Each failing control is a Panel whose property accessors throw once it is armed; the failure is armed only
    /// after Apply (or before Revert), so the setup itself is not affected.
    /// Registration: <c>SkinIsolationChecks.AddTo(cases);</c> in SelfCheckRunner.Run, and <c>Tests\SelfCheck\SkinIsolationChecks.cs</c>
    /// in the csproj (Balthus, late 2026-11-28).
    /// </summary>
    internal static class SkinIsolationChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("SkinIsolation.Apply.ThrowingBackColorKeepsSiblingsThemed", ThrowingBackColorKeepsSiblingsThemed));
            cases.Add(new SelfCheckCase("SkinIsolation.Revert.ThrowingSetterKeepsSiblingsRestored", ThrowingSetterKeepsSiblingsRestored));
        }

        // A panel whose colour getter throws when armed (the apply walk's pre-check reads it).
        private sealed class GetterFailPanel : System.Windows.Forms.Panel
        {
            public bool Armed;

            public override Color BackColor
            {
                get
                {
                    if (Armed)
                    {
                        throw new InvalidOperationException("colour read fails (self-check)");
                    }
                    return base.BackColor;
                }
                set { base.BackColor = value; }
            }
        }

        // A panel whose font setter throws when armed (the revert walk writes the font back).
        private sealed class SetterFailPanel : System.Windows.Forms.Panel
        {
            public bool Armed;

            public override Font Font
            {
                get { return base.Font; }
                set
                {
                    if (Armed)
                    {
                        throw new InvalidOperationException("font write fails (self-check)");
                    }
                    base.Font = value;
                }
            }
        }

        private static void ThrowingBackColorKeepsSiblingsThemed()
        {
            using (Form form = new Form())
            using (System.Windows.Forms.Panel host = new System.Windows.Forms.Panel())
            using (GetterFailPanel bad = new GetterFailPanel())
            using (TextBox sibling = new TextBox())
            {
                host.Controls.Add(bad);
                host.Controls.Add(sibling);
                form.Controls.Add(host);

                bad.Armed = true;
                try
                {
                    // Must not throw: the failure is contained to the bad control.
                    OldDarkSkin.Apply(form);
                }
                finally
                {
                    bad.Armed = false;
                }

                SelfCheckAssert.Equal(OldDarkSkin.Input.ToArgb(), sibling.BackColor.ToArgb(), "a text box after a control whose colour read throws is still themed");
            }
        }

        private static void ThrowingSetterKeepsSiblingsRestored()
        {
            using (Form form = new Form())
            using (System.Windows.Forms.Panel host = new System.Windows.Forms.Panel())
            using (SetterFailPanel bad = new SetterFailPanel())
            using (TextBox sibling = new TextBox())
            {
                // The bad panel gets its own non-default font, so Apply changes it (FontChanged) and Revert must write it back.
                bad.Font = new Font(FontFamily.GenericSansSerif, 7F);
                host.Controls.Add(bad);
                host.Controls.Add(sibling);
                form.Controls.Add(host);

                Color stock = sibling.BackColor;
                OldDarkSkin.Apply(form);
                SelfCheckAssert.Equal(OldDarkSkin.Input.ToArgb(), sibling.BackColor.ToArgb(), "precondition: the sibling is themed before the revert");

                OldDarkSkin.Enabled = false;
                bad.Armed = true;
                try
                {
                    // The bad control's font write throws; the revert must still reach the sibling.
                    OldDarkSkin.Revert(form);
                }
                finally
                {
                    bad.Armed = false;
                    OldDarkSkin.Enabled = true;
                }

                SelfCheckAssert.Equal(stock.ToArgb(), sibling.BackColor.ToArgb(), "revert reaches the sibling after a control whose font write throws");
            }
        }
    }
}
#endif

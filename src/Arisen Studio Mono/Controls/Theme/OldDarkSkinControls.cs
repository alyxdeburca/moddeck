using System;
using System.Drawing;
using System.Windows.Forms;

namespace ArisenStudio.Controls
{
    /// <summary>
    /// The dark look of the controls the stock WinForms renderers would otherwise draw light: menus and context menus (hover
    /// and drop-down colours), tooltips, disabled text boxes, and the close-mark hover. Every colour decision is a pure function
    /// here so it can be checked without a window (Tests/SelfCheck/OldDarkSkinControlChecks.cs). The skin (OldDarkSkin) calls them.
    /// Which values come from the old app is cited on each member; the rest are chosen to match the screenshots and need a
    /// screenshot compare on the builder.
    /// </summary>
    public static class OldDarkSkinControls
    {
        /// <summary>Close-mark hover tint (Signal Vermilion-red).</summary>
        public static readonly Color CloseHover = Color.FromArgb(229, 72, 42);

        /// <summary>Tooltip background. NOT in the old code (the old tooltips were the DevExpress skin's): the dark panel colour.</summary>
        public static Color ToolTipBack()
        {
            return OldDarkSkin.Panel;
        }

        /// <summary>Tooltip text. The skin's main text colour (GameCheatsDialog.Designer.cs:271).</summary>
        public static Color ToolTipFore()
        {
            return OldDarkSkin.Text;
        }

        /// <summary>
        /// Text colour of a text box, combo box or spin box: the skin's text colour when enabled, the disabled colour when not.
        /// The disabled colour is SystemColors.ControlDarkDark, the old disabled tile text (MainWindow.Designer.cs:1848).
        /// </summary>
        public static Color TextForeColour(bool enabled)
        {
            return enabled ? OldDarkSkin.Text : OldDarkSkin.Disabled;
        }

        /// <summary>The highlight of a hovered menu item: the skin's hover colour (MainWindow.Designer.cs:1814).</summary>
        public static Color MenuHover()
        {
            return OldDarkSkin.Hover;
        }

        /// <summary>
        /// Makes a tooltip draw on the dark palette: owner-drawn, sized to its text, with ToolTipBack and ToolTipFore.
        /// Never throws. Call it once for each ToolTip the app creates (ToolTip is a component, not a control).
        /// </summary>
        public static void ThemeToolTip(ToolTip tip)
        {
            if (tip == null)
            {
                return;
            }

            try
            {
                tip.OwnerDraw = true;
                tip.Popup -= OnPopup;
                tip.Popup += OnPopup;
                tip.Draw -= OnDraw;
                tip.Draw += OnDraw;
            }
            catch (Exception)
            {
                // A tooltip that cannot be owner-drawn keeps the stock look.
            }
        }

        private static void OnPopup(object sender, PopupEventArgs e)
        {
            Font font = e.AssociatedControl == null ? SystemFonts.MessageBoxFont : e.AssociatedControl.Font;
            Size text = TextRenderer.MeasureText(TipText(sender, e), font);
            e.ToolTipSize = new Size(text.Width + 12, text.Height + 8);
        }

        private static void OnDraw(object sender, DrawToolTipEventArgs e)
        {
            using (SolidBrush back = new SolidBrush(ToolTipBack()))
            {
                e.Graphics.FillRectangle(back, e.Bounds);
            }

            using (Pen border = new Pen(OldDarkSkin.BorderStrong))
            {
                e.Graphics.DrawRectangle(border, e.Bounds.X, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 1), Math.Max(0, e.Bounds.Height - 1));
            }

            using (SolidBrush fore = new SolidBrush(ToolTipFore()))
            {
                e.Graphics.DrawString(e.ToolTipText, e.Font, fore, e.Bounds.X + 6, e.Bounds.Y + 4);
            }
        }

        private static string TipText(object sender, PopupEventArgs e)
        {
            // The popup event does not carry the text in every framework version; the tooltip's own text is the source when known.
            ToolTip tip = sender as ToolTip;
            if (tip != null && e.AssociatedControl != null)
            {
                string text = tip.GetToolTip(e.AssociatedControl);
                if (!string.IsNullOrEmpty(text))
                {
                    return text;
                }
            }

            return string.Empty;
        }

        /// <summary>
        /// The menu colours of the dark skin: the hover, the drop-down background, the borders and the image margin. A
        /// ToolStripProfessionalRenderer with this table draws menus and context menus dark. Each override is a skin colour.
        /// </summary>
        public sealed class DarkMenuColors : ProfessionalColorTable
        {
            public override Color MenuItemSelected
            {
                get { return MenuHover(); }
            }

            public override Color MenuItemSelectedGradientBegin
            {
                get { return MenuHover(); }
            }

            public override Color MenuItemSelectedGradientEnd
            {
                get { return MenuHover(); }
            }

            public override Color MenuItemBorder
            {
                get { return OldDarkSkin.Border; }
            }

            public override Color MenuBorder
            {
                get { return OldDarkSkin.Border; }
            }

            public override Color ToolStripDropDownBackground
            {
                get { return OldDarkSkin.Panel; }
            }

            public override Color ImageMarginGradientBegin
            {
                get { return OldDarkSkin.Panel; }
            }

            public override Color ImageMarginGradientMiddle
            {
                get { return OldDarkSkin.Panel; }
            }

            public override Color ImageMarginGradientEnd
            {
                get { return OldDarkSkin.Panel; }
            }

            public override Color ToolStripGradientBegin
            {
                get { return OldDarkSkin.Panel; }
            }

            public override Color ToolStripGradientEnd
            {
                get { return OldDarkSkin.Panel; }
            }

            // The strip behind menus, the tool strip panel (the area a MenuStrip sits in) and the overflow button. The stock table
            // paints these in the system Control colour, which is cream on Mono (CI run 19, the XboxGameSaveResigner top band).
            public override Color ToolStripGradientMiddle
            {
                get { return OldDarkSkin.Panel; }
            }

            public override Color ToolStripPanelGradientBegin
            {
                get { return OldDarkSkin.Panel; }
            }

            public override Color ToolStripPanelGradientEnd
            {
                get { return OldDarkSkin.Panel; }
            }

            public override Color MenuStripGradientBegin
            {
                get { return OldDarkSkin.Panel; }
            }

            public override Color MenuStripGradientEnd
            {
                get { return OldDarkSkin.Panel; }
            }

            public override Color OverflowButtonGradientBegin
            {
                get { return OldDarkSkin.Panel; }
            }

            public override Color OverflowButtonGradientMiddle
            {
                get { return OldDarkSkin.Panel; }
            }

            public override Color OverflowButtonGradientEnd
            {
                get { return OldDarkSkin.Panel; }
            }
        }

        /// <summary>Signal Vermilion accent line under the selected tab (#ff5a26).</summary>
        public static readonly Color TabAccent = OldDarkSkin.Accent;

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TabControl, object> OwnerDrawnTabs =
            new System.Runtime.CompilerServices.ConditionalWeakTable<TabControl, object>();

        /// <summary>
        /// Makes a TabControl draw its tabs on the dark palette: owner-drawn, flat, with the accent line under the selected tab.
        /// Registered once per TabControl. The draw is the same whether the skin is on or off (the stock colours then).
        /// Used by the skin for every native TabControl and by PageTabs (Controls/PageTabs.cs). Never throws.
        /// </summary>
        public static void ThemeTabControl(TabControl tabs)
        {
            if (tabs == null)
            {
                return;
            }

            try
            {
                tabs.DrawMode = TabDrawMode.OwnerDrawFixed;
                tabs.DrawItem -= OnTabDrawItem;
                tabs.DrawItem += OnTabDrawItem;
                // The strip beside and behind the tabs is not drawn by DrawItem; on Mono it stays the light system colour.
                tabs.Paint -= OnTabsPaint;
                tabs.Paint += OnTabsPaint;

                object seen;
                if (!OwnerDrawnTabs.TryGetValue(tabs, out seen))
                {
                    OwnerDrawnTabs.Add(tabs, tabs);
                }
            }
            catch (Exception)
            {
                // A tab control that cannot be owner-drawn keeps the stock headers.
            }
        }

        private static void OnTabDrawItem(object sender, DrawItemEventArgs e)
        {
            TabControl tabs = sender as TabControl;
            if (tabs != null)
            {
                DrawTab(tabs, e);
            }
        }

        // Fills the tab strip (the area above the page, behind the tabs) with the skin's panel colour when the skin is on.
        // With the skin off nothing is drawn, so the stock strip shows. Never throws.
        private static void OnTabsPaint(object sender, PaintEventArgs e)
        {
            try
            {
                TabControl tabs = sender as TabControl;
                if (tabs == null || !OldDarkSkin.Enabled || tabs.TabCount == 0)
                {
                    return;
                }

                int stripHeight = tabs.DisplayRectangle.Top;
                if (stripHeight <= 0)
                {
                    return;
                }

                using (SolidBrush strip = new SolidBrush(OldDarkSkin.Panel))
                {
                    e.Graphics.FillRectangle(strip, new Rectangle(0, 0, tabs.Width, stripHeight));
                }
            }
            catch (Exception)
            {
                // A failed paint of the strip keeps the stock strip; it must never break the page.
            }
        }

        /// <summary>The tab's background, text and accent colours: the skin's panel and text colours when the skin is on.</summary>
        public static void TabColours(bool skinOn, out Color back, out Color fore, out bool accent)
        {
            back = skinOn ? OldDarkSkin.Panel : SystemColors.Control;
            fore = skinOn ? OldDarkSkin.Text : SystemColors.ControlText;
            accent = skinOn;
        }

        /// <summary>Draws one tab: the background, the centred caption and, under the selected tab, the accent line.</summary>
        public static void DrawTab(TabControl tabs, DrawItemEventArgs e)
        {
            Rectangle bounds = tabs.GetTabRect(e.Index);
            bool selected = e.Index == tabs.SelectedIndex;

            Color back;
            Color fore;
            bool accent;
            TabColours(OldDarkSkin.Enabled, out back, out fore, out accent);

            using (SolidBrush background = new SolidBrush(back))
            {
                e.Graphics.FillRectangle(background, bounds);
            }

            using (SolidBrush text = new SolidBrush(fore))
            using (StringFormat format = new StringFormat())
            {
                format.Alignment = StringAlignment.Center;
                format.LineAlignment = StringAlignment.Center;
                e.Graphics.DrawString(tabs.TabPages[e.Index].Text, tabs.Font, text, bounds, format);
            }

            if (selected && accent)
            {
                using (SolidBrush line = new SolidBrush(TabAccent))
                {
                    e.Graphics.FillRectangle(line, bounds.X, bounds.Bottom - 3, bounds.Width, 3);
                }
            }
        }

        /// <summary>
        /// Finds the ToolTip components of an owner (a form or a page) and themes them, so no page has to call ThemeToolTip itself:
        /// the ToolTip fields of the owner and its base classes, and any ToolTip in an IContainer field (the designer's components).
        /// Returns how many ToolTips were themed. Never throws.
        /// </summary>
        public static int ThemeToolTipsOn(object owner)
        {
            int count = 0;
            if (owner == null)
            {
                return 0;
            }

            try
            {
                for (Type type = owner.GetType(); type != null && type != typeof(object); type = type.BaseType)
                {
                    System.Reflection.FieldInfo[] fields = type.GetFields(System.Reflection.BindingFlags.Instance
                        | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                        | System.Reflection.BindingFlags.DeclaredOnly);

                    foreach (System.Reflection.FieldInfo field in fields)
                    {
                        if (typeof(ToolTip).IsAssignableFrom(field.FieldType) || typeof(System.ComponentModel.IContainer).IsAssignableFrom(field.FieldType))
                        {
                            object value = field.GetValue(owner);
                            count += ThemeToolTipValue(value);
                        }
                    }
                }
            }
            catch (Exception)
            {
                // A form whose fields cannot be read keeps the stock tooltips.
            }

            return count;
        }

        private static int ThemeToolTipValue(object value)
        {
            ToolTip tip = value as ToolTip;
            if (tip != null)
            {
                ThemeToolTip(tip);
                return 1;
            }

            System.ComponentModel.IContainer container = value as System.ComponentModel.IContainer;
            if (container == null)
            {
                return 0;
            }

            int count = 0;
            foreach (System.ComponentModel.IComponent component in container.Components)
            {
                ToolTip componentTip = component as ToolTip;
                if (componentTip != null)
                {
                    ThemeToolTip(componentTip);
                    count++;
                }
            }

            return count;
        }

        /// <summary>
        /// Puts the stock tooltips back for the owner's ToolTip fields and components (the same search as ThemeToolTipsOn):
        /// the owner-draw is switched off and the skin's handlers are removed. Never throws.
        /// </summary>
        public static int RevertToolTipsOn(object owner)
        {
            int count = 0;
            if (owner == null)
            {
                return 0;
            }

            try
            {
                for (Type type = owner.GetType(); type != null && type != typeof(object); type = type.BaseType)
                {
                    System.Reflection.FieldInfo[] fields = type.GetFields(System.Reflection.BindingFlags.Instance
                        | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                        | System.Reflection.BindingFlags.DeclaredOnly);

                    foreach (System.Reflection.FieldInfo field in fields)
                    {
                        if (typeof(ToolTip).IsAssignableFrom(field.FieldType) || typeof(System.ComponentModel.IContainer).IsAssignableFrom(field.FieldType))
                        {
                            count += RevertToolTipValue(field.GetValue(owner));
                        }
                    }
                }
            }
            catch (Exception)
            {
                // Same rule as ThemeToolTipsOn: never throw.
            }

            return count;
        }

        private static int RevertToolTipValue(object value)
        {
            ToolTip tip = value as ToolTip;
            if (tip != null)
            {
                RevertToolTip(tip);
                return 1;
            }

            System.ComponentModel.IContainer container = value as System.ComponentModel.IContainer;
            if (container == null)
            {
                return 0;
            }

            int count = 0;
            foreach (System.ComponentModel.IComponent component in container.Components)
            {
                ToolTip componentTip = component as ToolTip;
                if (componentTip != null)
                {
                    RevertToolTip(componentTip);
                    count++;
                }
            }

            return count;
        }

        private static void RevertToolTip(ToolTip tip)
        {
            tip.Popup -= OnPopup;
            tip.Draw -= OnDraw;
            tip.OwnerDraw = false;
        }

        /// <summary>
        /// The dark menu renderer: the professional renderer with the dark colour table, and the skin's disabled text colour for disabled items
        /// (the framework's disabled text is the system grey, which is not legible on the dark menus). Shared by DarkRenderer().
        /// </summary>
        public sealed class DarkToolStripRenderer : ToolStripProfessionalRenderer
        {
            public DarkToolStripRenderer() : base(new DarkMenuColors())
            {
                RoundedEdges = false;
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                if (e == null || e.Graphics == null || e.ToolStrip == null)
                {
                    return;
                }

                Rectangle r = e.AffectedBounds;
                if (r.Width <= 1 || r.Height <= 1)
                {
                    return;
                }

                if (e.ToolStrip is ToolStripDropDown)
                {
                    using (Pen pen = new Pen(OldDarkSkin.BorderStrong))
                    {
                        e.Graphics.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
                    }
                    return;
                }

                if (e.ToolStrip is MenuStrip)
                {
                    using (Pen pen = new Pen(OldDarkSkin.Border))
                    {
                        e.Graphics.DrawLine(pen, r.X, r.Bottom - 1, r.Right - 1, r.Bottom - 1);
                    }
                    return;
                }

                if (e.ToolStrip is StatusStrip)
                {
                    using (Pen pen = new Pen(OldDarkSkin.Border))
                    {
                        e.Graphics.DrawLine(pen, r.X, r.Y, r.Right - 1, r.Y);
                    }
                }
            }

            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                if (e == null || e.Graphics == null || e.Item == null)
                {
                    return;
                }

                using (Pen pen = new Pen(OldDarkSkin.Border))
                {
                    if (e.Vertical)
                    {
                        int x = e.Item.Width / 2;
                        e.Graphics.DrawLine(pen, x, 4, x, e.Item.Height - 5);
                    }
                    else
                    {
                        int y = e.Item.Height / 2;
                        e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 8, y);
                    }
                }
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                if (e != null && e.Item != null && !e.Item.Enabled)
                {
                    e.TextColor = OldDarkSkin.Disabled;
                }
                base.OnRenderItemText(e);
            }
        }

        private static ToolStripRenderer _stockGlobalRenderer;
        private static bool _globalRendererSet;

        /// <summary>
        /// Makes the dark renderer the application's default (ToolStripManager.Renderer), so a ToolStripPanel, a container's tool strip area
        /// and any strip with the default render mode are painted dark too. Strips with their own renderer (the ribbon) are not affected.
        /// The stock renderer is kept for <see cref="RevertGlobalRenderer"/>. Does nothing when the skin is off. Never throws.
        /// </summary>
        public static void ApplyGlobalRenderer()
        {
            if (!OldDarkSkin.Enabled || _globalRendererSet)
            {
                return;
            }

            try
            {
                _stockGlobalRenderer = ToolStripManager.Renderer;
                ToolStripManager.Renderer = DarkRenderer();
                _globalRendererSet = true;
            }
            catch (Exception)
            {
                // A platform that refuses the default renderer keeps the stock one.
            }
        }

        /// <summary>Puts back the stock default renderer that <see cref="ApplyGlobalRenderer"/> replaced. Never throws.</summary>
        public static void RevertGlobalRenderer()
        {
            if (!_globalRendererSet)
            {
                return;
            }

            try
            {
                ToolStripManager.Renderer = _stockGlobalRenderer;
            }
            catch (Exception)
            {
                // Nothing to restore beyond the stock renderer already in place.
            }

            _globalRendererSet = false;
        }

        private static ToolStripRenderer _darkRenderer;

        /// <summary>The shared dark renderer for menu strips and context menus. Created once.</summary>
        public static ToolStripRenderer DarkRenderer()
        {
            if (_darkRenderer == null)
            {
                _darkRenderer = new DarkToolStripRenderer();
            }

            return _darkRenderer;
        }
    }
}

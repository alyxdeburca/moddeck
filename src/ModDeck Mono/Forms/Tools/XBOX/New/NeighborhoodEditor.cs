using System;
using System.Drawing;
using System.Resources;
using System.Windows.Forms;

namespace ArisenStudio.Forms.Tools.XBOX
{
    /// <summary>
    /// Changes the console name and icon color that Xbox Neighborhood shows.
    /// Stock WinForms port of the old DevExpress NeighborhoodEditor form. The console calls are not ported;
    /// they sit behind IXboxNeighborhood.
    /// Host hook, set before the form is shown:
    ///  - Neighborhood: the console boundary (default: a stub that fails with a message).
    /// </summary>
    public class NeighborhoodEditor : Form
    {
        private readonly Label _labelName;
        private readonly Label _labelIcon;
        private readonly TextBox _textBoxName;
        private readonly Button _buttonSetName;
        private readonly ArisenStudio.Controls.DarkComboBox _comboIcon;

        public NeighborhoodEditor()
        {
            ToolFormSupport.ConfigureForm(this, false);

            int h = Font.Height;
            int pad = h / 2;

            _labelName = ToolFormSupport.NewLabel(string.Empty);
            _labelIcon = ToolFormSupport.NewLabel(string.Empty);
            // Old designer (NeighborhoodEditor.Designer.cs:47-92): two header labels above their fields, the name box at x=12 (153 px wide)
            // and the icon combo at x=171 (107 px wide). The labels sit in row 0 and the fields in row 1, as in the old layout.
            _textBoxName = new TextBox { Width = h * 10, Margin = new Padding(0, 0, pad, 0) };
            _buttonSetName = ToolFormSupport.NewButton(this, 6);
            _buttonSetName.Margin = new Padding(0);
            // Explicit height: the combo's implicit height here is about 20 px and its drawn box needs about 28 px (same cut as ConsoleManager, measured).
            _comboIcon = new ArisenStudio.Controls.DarkComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = h * 7, Height = h + 8, Margin = Padding.Empty };
            _comboIcon.Items.AddRange(new object[] { "Black", "Blue", "BlueGray", "White" });

            // The old DevExpress edit button inside the name box is a separate Set button here (stock WinForms; see the ledger).
            FlowLayoutPanel nameRow = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = false,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            nameRow.Controls.Add(_textBoxName);
            nameRow.Controls.Add(_buttonSetName);

            TableLayoutPanel root = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                RowCount = 2,
                Margin = Padding.Empty,
                Padding = new Padding(pad)
            };
            _ = root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _ = root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _ = root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _ = root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.Controls.Add(_labelName, 0, 0);
            root.Controls.Add(_labelIcon, 1, 0);
            root.Controls.Add(nameRow, 0, 1);
            root.Controls.Add(_comboIcon, 1, 1);
            Controls.Add(root);

            _buttonSetName.Click += ButtonSetName_Click;
            _comboIcon.SelectionChangeCommitted += ComboIcon_SelectionChangeCommitted;

            ApplyLanguage();

            // Old NeighborhoodEditor.Designer.cs ClientSize 290 x 69, scaled to the font. The content's own size is the floor,
            // so the Set button and the icon list are never clipped.
            ClientSize = XboxFormSize.AtLeast(XboxFormSize.Scale(290, 69, h), root.PreferredSize);
        }

        /// <summary>
        /// Localisation source for the texts. Null (the default) shows the English texts. Set it before the form is shown.
        /// </summary>
        public ResourceManager Language { get; set; }

        /// <summary>
        /// Console boundary. The default is a stub that fails with a message; see IXboxNeighborhood.
        /// </summary>
        public IXboxNeighborhood Neighborhood { get; set; } = UnavailableXboxConsoleAccess.Instance;

        /// <summary>
        /// Name to show in the box when the form opens (for example the current console name). Optional.
        /// </summary>
        public string InitialName { get; set; }

        private string Text_(string key, string fallback)
        {
            return ToolFormSupport.Lookup(Language, key, fallback);
        }

        private void ApplyLanguage()
        {
            Text = Text_("NEIGHBORHOOD_EDITOR", "Neighborhood Editor");
            _labelName.Text = "Console Name";
            _labelIcon.Text = "Icon Color";
            _buttonSetName.Text = Text_("LABEL_SET", "Set");
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ApplyLanguage();

            if (!string.IsNullOrEmpty(InitialName))
            {
                _textBoxName.Text = InitialName;
            }
        }

        private void ButtonSetName_Click(object sender, EventArgs e)
        {
            try
            {
                Neighborhood.ChangeName(_textBoxName.Text);
                ToolFormSupport.ShowInfo(this, Text_("SUCCESS", "Success"), "Changed Xbox Name. Refresh Neighborhood to see the new name.");
            }
            catch (Exception ex)
            {
                ReportFailure("Unable to change the console name.", ex);
            }
        }

        private void ComboIcon_SelectionChangeCommitted(object sender, EventArgs e)
        {
            if (_comboIcon.SelectedIndex < 0)
            {
                return;
            }

            try
            {
                Neighborhood.ChangeIcon((XboxIconColor)_comboIcon.SelectedIndex);
                ToolFormSupport.ShowInfo(this, Text_("SUCCESS", "Success"), "Changed Xbox Icon. Refresh Neighborhood to see the new icon.");
            }
            catch (Exception ex)
            {
                ReportFailure("Unable to change the console icon.", ex);
            }
        }

        private void ReportFailure(string message, Exception ex)
        {
            ToolFormSupport.LogError(ex, message);
            ToolFormSupport.ShowError(this, Text_("ERROR", "Error"), message + "\n\nError Message: " + ex.Message);
        }
    }
}

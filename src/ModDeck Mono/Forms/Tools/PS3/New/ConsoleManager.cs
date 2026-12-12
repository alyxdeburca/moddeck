using ArisenStudio.Controls;
using System;
using System.Drawing;
using System.Resources;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ArisenStudio.Forms.Tools.PS3
{
    /// <summary>
    /// PS3 console manager: temperatures, firmware details, console LEDs, buzzer, and setting the IDPS and PSID.
    /// Stock WinForms port of the old DevExpress ConsoleManager form (Forms/Tools/PS3/ConsoleManager.Designer.cs).
    /// Layout follows the old designer: Details (12,12) and LEDs and Buzzer (363,12) side by side, Console IDs across the bottom,
    /// client 705 wide. The console calls (PS3 Manager API) are not ported; they sit behind IPs3ConsoleControl.
    /// Host hooks, set before the form is shown:
    ///  - ConsoleControl: the console boundary (default: a stub whose Connect fails, so the form shows that message and closes).
    ///  - ConsoleAddress: the address of the console to connect to.
    /// </summary>
    public class ConsoleManager : Form
    {
        private readonly Label _headingTemperatures;
        private readonly Label _labelCell;
        private readonly Label _labelRsx;
        private readonly Label _labelFirmwareVersion;
        private readonly Label _labelFirmwareType;
        private readonly Label _labelCoreVersion;
        private readonly Label _valueTempCell;
        private readonly Label _valueTempRsx;
        private readonly Label _valueFirmwareVersion;
        private readonly Label _valueFirmwareType;
        private readonly Label _valueCoreVersion;
        private readonly Button _buttonRefresh;
        private readonly DarkGroupBox _groupDetails;

        private readonly Label _headingLeds;
        private readonly Label _headingBuzzer;
        private readonly Label _labelGreen;
        private readonly Label _labelRed;
        private readonly Label _labelMode;
        private readonly RadioGroupPanel _radioRed;
        private readonly RadioGroupPanel _radioGreen;
        private readonly RadioGroupPanel _radioBuzzer;
        private readonly Button _buttonSetLeds;
        private readonly Button _buttonRingBuzzer;
        private readonly DarkGroupBox _groupLeds;

        private readonly DarkGroupBox _groupIds;
        private readonly Label _labelIdps;
        private readonly Label _labelPsid;
        private readonly TextBox _textBoxIdps;
        private readonly TextBox _textBoxPsid;
        private readonly Button _buttonSetIdps;
        private readonly Button _buttonSetPsid;
        private readonly ToolStripStatusLabel _status;

        public ConsoleManager()
        {
            ToolFormSupport.ConfigureForm(this, false);

            int h = Font.Height;
            int pad = h / 2;

            // Details: old GroupDetails at (12,12), 343 x 245 (designer lines 329-347).
            _headingTemperatures = NewHeading();
            _labelCell = ToolFormSupport.NewLabel(string.Empty);
            _labelRsx = ToolFormSupport.NewLabel(string.Empty);
            _labelFirmwareVersion = ToolFormSupport.NewLabel(string.Empty);
            _labelFirmwareType = ToolFormSupport.NewLabel(string.Empty);
            _labelCoreVersion = ToolFormSupport.NewLabel(string.Empty);
            _valueTempCell = NewValueLabel();
            _valueTempRsx = NewValueLabel();
            _valueFirmwareVersion = NewValueLabel();
            _valueFirmwareType = NewValueLabel();
            _valueCoreVersion = NewValueLabel();
            _buttonRefresh = ToolFormSupport.NewButton(this, 8);

            // Old layout: Firmware Version / Firmware Type / Core Version on the left (values at x139), Temperatures heading and CELL / RSX on the right (x233, values x279).
            TableLayoutPanel details = ToolFormSupport.NewTable(
                new ColumnStyle(SizeType.AutoSize),
                // CI run 11: the Temperatures heading spans the last two columns and was cut to "Tempera". The value column is narrower now.
                new ColumnStyle(SizeType.Absolute, h * 4),
                new ColumnStyle(SizeType.AutoSize),
                new ColumnStyle(SizeType.Percent, 100F));

            int row = ToolFormSupport.AddRow(details, _labelFirmwareVersion, _valueFirmwareVersion);
            details.Controls.Add(_headingTemperatures, 2, row);
            details.SetColumnSpan(_headingTemperatures, 2);

            row = ToolFormSupport.AddRow(details, _labelFirmwareType, _valueFirmwareType);
            details.Controls.Add(_labelCell, 2, row);
            details.Controls.Add(_valueTempCell, 3, row);

            row = ToolFormSupport.AddRow(details, _labelCoreVersion, _valueCoreVersion);
            details.Controls.Add(_labelRsx, 2, row);
            details.Controls.Add(_valueTempRsx, 3, row);

            ToolFormSupport.AddFullRow(details, _buttonRefresh, false);
            _groupDetails = NewGroup(pad, details);

            // LEDs and buzzer: old GroupLedBuzzers at (363,12), 330 x 245 (designer lines 446-463).
            // Columns: green (x15), red (x112), buzzer (x212). Radio lists stand vertically, as the old RadioGroup did.
            _headingLeds = NewHeading();
            _headingBuzzer = NewHeading();
            _labelGreen = ToolFormSupport.NewLabel(string.Empty);
            _labelRed = ToolFormSupport.NewLabel(string.Empty);
            _labelMode = ToolFormSupport.NewLabel(string.Empty);
            string[] ledModes = { "Off", "On", "Blink Fast", "Blink Slow" };
            _radioRed = NewVerticalRadioGroup(ledModes);
            _radioGreen = NewVerticalRadioGroup(ledModes);
            _radioBuzzer = NewVerticalRadioGroup(new[] { "Single", "Double", "Triple" });
            _buttonSetLeds = ToolFormSupport.NewButton(this, 8);
            _buttonRingBuzzer = ToolFormSupport.NewButton(this, 8);

            TableLayoutPanel leds = ToolFormSupport.NewTable(
                new ColumnStyle(SizeType.Absolute, h * 5),
                new ColumnStyle(SizeType.Absolute, h * 5),
                new ColumnStyle(SizeType.Percent, 100F));
            AddAutoRows(leds, 4);
            leds.Controls.Add(_headingLeds, 0, 0);
            leds.SetColumnSpan(_headingLeds, 2);
            leds.Controls.Add(_headingBuzzer, 2, 0);
            leds.Controls.Add(_labelGreen, 0, 1);
            leds.Controls.Add(_labelRed, 1, 1);
            leds.Controls.Add(_labelMode, 2, 1);
            leds.Controls.Add(_radioGreen, 0, 2);
            leds.Controls.Add(_radioRed, 1, 2);
            leds.Controls.Add(_radioBuzzer, 2, 2);
            leds.Controls.Add(_buttonSetLeds, 0, 3);
            leds.SetColumnSpan(_buttonSetLeds, 2);
            leds.Controls.Add(_buttonRingBuzzer, 2, 3);
            _groupLeds = NewGroup(pad, leds);

            // Console IDs: old GroupConsoleIds at (12,266), 681 x 111 (designer lines 616-629).
            _labelIdps = ToolFormSupport.NewLabel(string.Empty);
            _labelPsid = ToolFormSupport.NewLabel(string.Empty);
            // Text boxes stretch across their cell and keep their own height; labels and Set buttons centre on the same row, as the old designer's PSID label sits level with its box.
            _textBoxIdps = new TextBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, MaxLength = 32, Margin = new Padding(0, pad / 4, pad, pad / 4) };
            _textBoxPsid = new TextBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, MaxLength = 32, Margin = new Padding(0, pad / 4, pad, pad / 4) };
            _buttonSetIdps = ToolFormSupport.NewButton(this, 6);
            _buttonSetPsid = ToolFormSupport.NewButton(this, 6);
            _buttonSetIdps.Margin = new Padding(0, pad / 4, 0, pad / 4);
            _buttonSetPsid.Margin = new Padding(0, pad / 4, 0, pad / 4);

            TableLayoutPanel ids = ToolFormSupport.NewTable(new ColumnStyle(SizeType.AutoSize), new ColumnStyle(SizeType.Percent, 100F), new ColumnStyle(SizeType.AutoSize));
            int idRow = ToolFormSupport.AddRow(ids, _labelIdps, _textBoxIdps);
            ids.Controls.Add(_buttonSetIdps, 2, idRow);
            idRow = ToolFormSupport.AddRow(ids, _labelPsid, _textBoxPsid);
            ids.Controls.Add(_buttonSetPsid, 2, idRow);
            _groupIds = NewGroup(pad, ids);

            // Two groups side by side on the top row, Console IDs across the bottom row.
            TableLayoutPanel root = ToolFormSupport.NewTable(new ColumnStyle(SizeType.Percent, 50F), new ColumnStyle(SizeType.Percent, 50F));
            root.Padding = new Padding(pad);
            root.AutoSize = false;
            _groupDetails.Margin = new Padding(0, 0, pad / 2, pad);
            _groupLeds.Margin = new Padding(pad / 2, 0, 0, pad);
            // The group rows size to their content, so the text fits at the Linux font. The old designer's heights (groups 245 and 111
            // px, MainWindow designer lines 345, 461, 627 in ConsoleManager.Designer.cs) are the reference for the window height below.
            int detailsRow = ToolFormSupport.AddRow(root, _groupDetails, _groupLeds);
            root.RowStyles[detailsRow].SizeType = SizeType.AutoSize;
            int idsRow = ToolFormSupport.AddFullRow(root, _groupIds, false);
            root.RowStyles[idsRow].SizeType = SizeType.AutoSize;
            // Spare height goes to this filler row, not into a group row (as BackupFilesManager does).
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowCount = root.RowStyles.Count;

            Controls.Add(root);
            _status = ToolFormSupport.AddStatusBar(this);

            _buttonRefresh.Click += ButtonRefresh_Click;
            _buttonSetLeds.Click += ButtonSetLeds_Click;
            _buttonRingBuzzer.Click += ButtonRingBuzzer_Click;
            _buttonSetIdps.Click += ButtonSetIdps_Click;
            _buttonSetPsid.Click += ButtonSetPsid_Click;

            ApplyLanguage();
            SetControlsEnabled(false);

            // Client size: old designer 705 x 414 (ConsoleManager.Designer.cs:724), status bar included. The height scales with the
            // font (the old font, Segoe UI 9.25, is about 16 px high on screen), so the groups keep their proportion on Linux.
            // UNVERIFIED: needs a screenshot compare on the builder.
            // Q-058 / Q-070 / Q-071 / Q-099 / Q-107 (settled): keep the manager within the 800 px height on a small font. AutoScroll
            // lets the content scroll instead of being cut off; the Xbox manager already sets it (Forms/Tools/XBOX/New/ConsoleManager.cs:221).
            AutoScroll = true;
            ClientSize = new Size(705, (int)Math.Round(414.0 * h / 16.0));
        }

        /// <summary>
        /// Localisation source for the texts. Null (the default) shows the English texts. Set it before the form is shown.
        /// </summary>
        public ResourceManager Language { get; set; }

        /// <summary>
        /// Console boundary. The default is a stub that fails with a message; see IPs3ConsoleControl.
        /// </summary>
        public IPs3ConsoleControl ConsoleControl { get; set; } = new UnavailablePs3ConsoleControl();

        /// <summary>
        /// Address (IP) of the console to connect to.
        /// </summary>
        public string ConsoleAddress { get; set; }

        private Label NewHeading()
        {
            // Old headings (LED Colours, Buzzer, Temperatures) are bold Segoe UI 9.25 (designer lines 411, 485, 600).
            return new Label
            {
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                UseMnemonic = false,
                Font = new Font(Font, FontStyle.Bold),
                Margin = new Padding(0, 3, 6, 3),
                Text = string.Empty
            };
        }

        private static Label NewValueLabel()
        {
            return new Label
            {
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                UseMnemonic = false,
                Margin = new Padding(0, 3, 0, 3),
                Text = "-"
            };
        }

        private static RadioGroupPanel NewVerticalRadioGroup(string[] captions)
        {
            // -1: nothing selected at start, as the old RadioGroup (SelectedIndex default).
            return new RadioGroupPanel(captions, -1) { FlowDirection = FlowDirection.TopDown, WrapContents = false };
        }

        private static void AddAutoRows(TableLayoutPanel table, int count)
        {
            for (int i = 0; i < count; i++)
            {
                table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            }

            table.RowCount = table.RowStyles.Count;
        }

        private static DarkGroupBox NewGroup(int pad, Control content)
        {
            // Fixed height: the group is sized by its root row (Absolute), so it does not measure its content.
            DarkGroupBox group = new DarkGroupBox
            {
                Dock = DockStyle.Fill,
                AutoSize = false,
                Padding = new Padding(pad),
                Margin = new Padding(0, 0, 0, pad)
            };
            // The content fills the group. Its rows keep their own heights; a trailing Percent row takes the spare height.
            content.Dock = DockStyle.Fill;
            TableLayoutPanel table = content as TableLayoutPanel;
            if (table != null)
            {
                table.AutoSize = false;
                table.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
                table.RowCount = table.RowStyles.Count;
            }
            group.Controls.Add(content);
            return group;
        }

        /// <summary>
        /// Fix a row to an exact height in pixels.
        /// </summary>
        private static int FixRowHeight(TableLayoutPanel table, int row, int height)
        {
            RowStyle style = table.RowStyles[row];
            style.SizeType = SizeType.Absolute;
            style.Height = height;
            return row;
        }

        private string Text_(string key, string fallback)
        {
            return ToolFormSupport.Lookup(Language, key, fallback);
        }

        private void ApplyLanguage()
        {
            Text = Text_("CONSOLE_MANAGER", "Console Manager");

            _groupDetails.Text = Text_("LABEL_DETAILS", "Details");
            _headingTemperatures.Text = Text_("LABEL_TEMPERATURES", "Temperatures");
            _labelCell.Text = "CELL:";
            _labelRsx.Text = "RSX:";
            _labelFirmwareVersion.Text = Text_("LABEL_FIRMWARE_VERSION", "Firmware Version:");
            _labelFirmwareType.Text = Text_("LABEL_FIRMWARE_TYPE", "Firmware Type:");
            _labelCoreVersion.Text = Text_("LABEL_CORE_VERSION", "Core Version:");
            _buttonRefresh.Text = Text_("LABEL_REFRESH", "Refresh");

            _groupLeds.Text = Text_("LABEL_LEDS_AND_BUZZER", "LEDs && Buzzer");
            _headingLeds.Text = Text_("LABEL_LED_COLOURS", "LED Colours");
            _headingBuzzer.Text = Text_("LABEL_BUZZER", "Buzzer");
            _labelGreen.Text = Text_("LABEL_GREEN", "Green:");
            _labelRed.Text = Text_("LABEL_RED", "Red:");
            _labelMode.Text = Text_("LABEL_MODE", "Mode:");
            _buttonSetLeds.Text = Text_("LABEL_SET_LEDS", "Set LEDs");
            _buttonRingBuzzer.Text = Text_("LABEL_RING_BUZZER", "Ring Buzzer");

            _groupIds.Text = Text_("LABEL_CONSOLE_IDS", "Console IDs");
            _labelIdps.Text = "IDPS:";
            _labelPsid.Text = "PSID:";
            _buttonSetIdps.Text = Text_("LABEL_SET", "Set");
            _buttonSetPsid.Text = Text_("LABEL_SET", "Set");
        }

        private void SetControlsEnabled(bool enabled)
        {
            _buttonRefresh.Enabled = enabled;
            _buttonSetLeds.Enabled = enabled;
            _buttonRingBuzzer.Enabled = enabled;
            _buttonSetIdps.Enabled = enabled;
            _buttonSetPsid.Enabled = enabled;
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);

            try
            {
                string address = ConsoleAddress;

                // en_US value is "Connecting to: {0}"; the old form passed it unformatted and showed the literal {0}.
                SetStatus(string.Format(Text_("CONNECTING_TO_CONSOLE", "Connecting to: {0}"), address ?? string.Empty));
                await Task.Run(() => ConsoleControl.Connect(address));

                if (ConsoleControl.IsConnected)
                {
                    SetStatus(Text_("SUCCESS_CONNECTED", "Successfully connected to console."));
                    SetControlsEnabled(true);
                    LoadDetails();
                }
                else
                {
                    SetStatus("Console Manager: " + Text_("UNABLE_TO_CONNECT", "Unable to connect to console."));
                    ToolFormSupport.ShowErrorAndClose(this, Text_("ERROR", "Error"), Text_("UNABLE_TO_CONNECT", "Unable to connect to console."));
                }
            }
            catch (Exception ex)
            {
                ToolFormSupport.LogError(ex, "Console Manager: unable to connect.");
                SetStatus("Console Manager: " + Text_("UNABLE_TO_CONNECT", "Unable to connect to console."));
                ToolFormSupport.ShowErrorAndClose(this, Text_("ERROR", "Error"), Text_("UNABLE_TO_CONNECT", "Unable to connect to console.") + "\n\n" + ex.Message);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            try
            {
                if (ConsoleControl.IsConnected)
                {
                    ConsoleControl.Disconnect();
                }
            }
            catch (Exception ex)
            {
                ToolFormSupport.LogError(ex, "Console Manager: unable to disconnect.");
            }

            base.OnFormClosing(e);
        }

        private void ButtonRefresh_Click(object sender, EventArgs e)
        {
            LoadDetails();
        }

        private void LoadDetails()
        {
            try
            {
                ReadTemperatures();
                _valueFirmwareVersion.Text = ReadField(() => ConsoleControl.GetFirmwareVersion());
                _valueFirmwareType.Text = ReadField(() => ConsoleControl.GetFirmwareType());
                _valueCoreVersion.Text = ReadField(() => ConsoleControl.GetCoreVersion());

                SetStatus("Successfully loaded console details.");
            }
            catch (Exception ex)
            {
                ToolFormSupport.LogError(ex, "Unable to fetch console details.");
                SetStatus("Unable to fetch console details.");
                ToolFormSupport.ShowError(this, Text_("ERROR", "Error"), "Unable to fetch console details.\n\nError Message: " + ex.Message);
            }
        }

        // Q-082: a value webMAN does not expose shows "Not available via webMAN" instead of failing the whole panel.
        private void ReadTemperatures()
        {
            try
            {
                uint cell;
                uint rsx;
                ConsoleControl.GetTemperatures(out cell, out rsx);
                _valueTempCell.Text = cell + " °C";
                _valueTempRsx.Text = rsx + " °C";
            }
            catch (NotSupportedException)
            {
                _valueTempCell.Text = NotAvailableText();
                _valueTempRsx.Text = NotAvailableText();
            }
        }

        private string ReadField(Func<string> read)
        {
            try
            {
                return read();
            }
            catch (NotSupportedException)
            {
                return NotAvailableText();
            }
        }

        private string NotAvailableText()
        {
            return Text_("NOT_AVAILABLE_VIA_WEBMAN", "Not available via webMAN");
        }

        private void ButtonSetLeds_Click(object sender, EventArgs e)
        {
            try
            {
                ConsoleControl.SetConsoleLed(Ps3LedColor.Green, (Ps3LedMode)Math.Max(0, _radioGreen.SelectedIndex));
                ConsoleControl.SetConsoleLed(Ps3LedColor.Red, (Ps3LedMode)Math.Max(0, _radioRed.SelectedIndex));
                SetStatus("Console LEDs have been set.");
            }
            catch (Exception ex)
            {
                ReportFailure("Unable to set the console LEDs.", ex);
            }
        }

        private void ButtonRingBuzzer_Click(object sender, EventArgs e)
        {
            try
            {
                ConsoleControl.RingBuzzer((Ps3BuzzerMode)Math.Max(0, _radioBuzzer.SelectedIndex));
                SetStatus("Ring buzzer set.");
            }
            catch (Exception ex)
            {
                ReportFailure("Unable to ring the buzzer.", ex);
            }
        }

        private void ButtonSetIdps_Click(object sender, EventArgs e)
        {
            if (ToolFormSupport.TryHexToBytes(_textBoxIdps.Text) == null || _textBoxIdps.Text.Length != 32)
            {
                ToolFormSupport.ShowError(this, Text_("ERROR", "Error"), "The IDPS must be 32 hexadecimal characters.");
                return;
            }

            try
            {
                ConsoleControl.SetConsoleId(_textBoxIdps.Text);
                SetStatus("IDPS has been set.");
            }
            catch (Exception ex)
            {
                ReportFailure("Unable to set the IDPS.", ex);
            }
        }

        private void ButtonSetPsid_Click(object sender, EventArgs e)
        {
            if (ToolFormSupport.TryHexToBytes(_textBoxPsid.Text) == null || _textBoxPsid.Text.Length != 32)
            {
                ToolFormSupport.ShowError(this, Text_("ERROR", "Error"), "The PSID must be 32 hexadecimal characters.");
                return;
            }

            try
            {
                ConsoleControl.SetPsid(_textBoxPsid.Text);
                SetStatus("PSID has been set.");
            }
            catch (Exception ex)
            {
                ReportFailure("Unable to set the PSID.", ex);
            }
        }

        private void ReportFailure(string message, Exception ex)
        {
            ToolFormSupport.LogError(ex, message);
            SetStatus(message);
            ToolFormSupport.ShowError(this, Text_("ERROR", "Error"), message + "\n\nError Message: " + ex.Message);
        }

        private void SetStatus(string text)
        {
            ToolFormSupport.SetStatusText(this, _status, text);
        }
    }
}

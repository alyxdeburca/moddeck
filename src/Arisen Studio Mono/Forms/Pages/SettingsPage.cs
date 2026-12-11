using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using ArisenStudio.Controls;
using ArisenStudio.Models.Resources;
using ArisenStudio.Runtime;
using ArisenStudio.Services.Extra;
using ArisenStudio.Shell;

namespace ArisenStudio.Forms.Pages
{
    /// <summary>
    /// The Settings page (slice S4, old PageSettings, ledger MW2-027 to MW2-065): six tabs (Interface, Mods, Console,
    /// Downloads, Cache, Discord) over a SettingsData object. Every toggle writes its property the moment it changes,
    /// as the old toggles did, then raises <see cref="SettingChanged"/> so the shell can save the settings and react
    /// (status bar, ribbon sync, Discord, language).
    ///
    /// Use: set <see cref="Settings"/> (it defaults to AppHost.Settings), subscribe to the events, register under
    /// ShellPageKeys.Settings. The page fills its controls from the settings every time it becomes visible
    /// (ledger MW2-032, the old NavigationItemSettings_Click calling LoadSettings).
    /// The page never starts Discord, switches the language, deletes the cache or opens a link itself.
    /// Captions follow the language: every caption that has an old resource key goes through <see cref="ApplyLanguage"/>.
    /// </summary>
    internal sealed class SettingsPage : UserControl, IShellPage
    {
        private const string CrowdinUrl = "https://crowdin.com/project/arisenstudio";

        // The six supported languages, by the names the old combo held (ledger MW2-027). Non-ASCII letters are escapes.
        private static readonly string[] Languages =
        {
            "English",
            "Espa\u00f1ol",
            "Portugu\u00eas (Brasil)",
            "Rom\u00e2n\u0103",
            "Svenska",
            "T\u00fcrk\u00e7e"
        };

        // Old en_US.resx text for each resource key this page uses, decoded ("&&" is the WinForms mnemonic escape).
        // This is the English fallback of PageUi.Text. A literal copy is checked in Tests/SelfCheck/SettingsPageTextChecks.cs.
        // Keys whose text is in the old designer only (no resx key) are not here: they are fixed English at their call site.
        internal static readonly Dictionary<string, string> EnglishByKey = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "LANGUAGE", "Language" },
            { "HELP_TRANSLATE", "Help translate Arisen Studio on Crowdin" },
            { "CUSTOMIZATION", "Customization" },
            { "AUTOMATION", "Automation" },
            { "USE_FORMATTED_FILE_SIZES", "Use formatted file sizes (e.g. \"3 MB\")" },
            { "USE_RELATIVE_TIMES", "Use relative times (e.g. \"3 months ago\")" },
            { "SHOW_GAMES_IN_EXTERNAL_DEVICES", "Show games list from external device" },
            { "AUTO_DETECT_GAME_TITLES", "Automatically detect game titles" },
            { "AUTO_LOAD_DIRECTORY_LISTINGS", "Automatically load directory listings" },
            { "REMEMBER_CONSOLE_DIRECTORY_PATH", "Remember last console directory path" },
            { "REMEMBER_LOCAL_DIRECTORY_PATH", "Remember last local directory path" },
            { "AUTO_DETECT_GAME_REGIONS", "Automatically detect game regions*" },
            { "INSTALL_MODS_TO_LOCAL_USB", "Install Game Mods/Plugins to local USB device" },
            { "INSTALL_HOMEBREW_TO_LOCAL_USB", "Install Homebrew to local USB device" },
            { "INSTALL_RESOURCES_TO_LOCAL_USB", "Install Resources to local USB device" },
            { "INSTALL_PACKAGES_TO_LOCAL_USB", "Install Packages to local USB device" },
            { "INSTALL_GAME_SAVES_TO_LOCAL_USB", "Install Game Saves to local USB device" },
            { "AUTO_DELETE_FILES_AFTER_INSTALLING", "Automatically delete local files after installing" },
            { "REMEMBER_GAME_REGIONS_WHEN_INSTALLING", "Remember game regions when installing" },
            { "ALWAYS_BACKUP_GAME_FILES", "Always backup current game files" },
            { "LABEL_INSTALL_IGNORE_REGIONS", "Force install unsupported regions*" },
            { "PACKAGES_INSTALL_FILE_PATH", "Packages Install File Path" },
            { "LAUNCH_FILE_PATH", "launch.ini File Path" },
            { "LABEL_APP_DATA", "App Data" },
            { "LABEL_DOWNLOADS", "Downloads" },
            { "LABEL_TEMP_FOLDER", "Temp Folder" },
            { "REFER_TO_BASE_DIRECTORY", "Use %BASE_DIR% to refer to the Base Directory." },
            { "DIRECTORIES_MUST_BE_WRITABLE", "All directories must be writable." },
            { "CLEAR_CACHE", "Clear Cache" },
            { "CLEAR_LOCAL_CACHE_ON_CLOSE", "Clear local cache on close" },
            { "CLEAR_CACHE_RESTART", "Clear && Restart" },
            { "RICH_PRESENCE", "Rich Presence" },
            { "SHOW_CURRENT_GAME_PLAYING", "Show current game playing" }
        };

        // One check box bound to a bool property of SettingsData.
        private sealed class ToggleBinding
        {
            public string Name;
            public DarkCheckBox Box;
            public Func<bool> Get;
            public Action<bool> Set;
        }

        // One text box bound to a string property of SettingsData.
        private sealed class PathBinding
        {
            public string Name;
            public TextBox Box;
            public Func<string> Get;
            public Action<string> Set;
            public Func<string, string> Normalize;
        }

        // One caption that follows the language: Compose gives its current text, Apply writes it to its control.
        private sealed class CaptionBinding
        {
            public Func<string> Compose;
            public Action<string> Apply;
        }

        private SettingsData settings = AppHost.Settings;
        private bool loading;

        // Keeps the warning tooltip alive for the life of the page (a ToolTip is a component and must be held).
        private readonly ToolTip forceInstallTip = new ToolTip { ToolTipIcon = ToolTipIcon.Warning };
        private bool discordAvailable = true;
        private Func<string, string> localizer;

        private readonly PageTabs tabs = new PageTabs();
        private readonly List<ToggleBinding> toggles = new List<ToggleBinding>();
        private readonly List<PathBinding> paths = new List<PathBinding>();
        private readonly List<CaptionBinding> captions = new List<CaptionBinding>();
        // CI run 23: the language combo was the stock cream drop-down. DarkComboBox has the same members (one for one).
        private readonly DarkComboBox comboLanguage = new DarkComboBox();
        private readonly LinkLabel linkTranslate = new LinkLabel();
        private readonly Button buttonClearCache = new Button();
        private readonly Label labelDiscordNote = new Label();
        private readonly List<Control> discordControls = new List<Control>();

        private ToggleBinding togglePresence;
        private ToggleBinding toggleShowGame;

        /// <summary>
        /// A setting was written. Name is the SettingsData property name (for example "UseRelativeTimes",
        /// "AlwaysShowCurrentGamePlaying", "InstallGameModsToUsbDevice"). The shell saves the settings and, for the
        /// ones it cares about, updates the status bar or the ribbon check button (ledger MW2-039, MW2-046).
        /// </summary>
        public event EventHandler<SettingChangedEventArgs> SettingChanged;

        /// <summary>
        /// The user picked a language (ledger MW2-030). Item is the name from the list. The shell switches the UI
        /// language and, if the language is not supported, calls <see cref="SelectLanguage"/> to put the old one back.
        /// </summary>
        public event EventHandler<ItemEventArgs<string>> LanguageChanged;

        /// <summary>
        /// A Discord toggle changed (ledger MW2-064, MW2-065). The settings are already written, including the knock-on
        /// change to the other toggle. The shell starts or stops the presence.
        /// </summary>
        public event EventHandler DiscordSettingsChanged;

        /// <summary>A link was clicked (ledger MW2-031). Item is the URL; the shell opens it in the system browser.</summary>
        public event EventHandler<ItemEventArgs<string>> LinkRequested;

        /// <summary>
        /// "Clear &amp; Restart" was clicked. The shell asks for confirmation first (D-57, D-232; a deliberate deviation from
        /// the old handler, MainWindow.cs 5444, which had no prompt). The shell deletes the cache folder and restarts the
        /// application. Application.Restart on Mono is UNVERIFIED.
        /// </summary>
        public event EventHandler ClearCacheRequested;

        public SettingsPage()
        {
            SuspendLayout();
            Font = SystemFonts.MessageBoxFont;

            tabs.Dock = DockStyle.Fill;
            tabs.AddPage("interface", "Interface", BuildInterfaceTab());
            tabs.AddPage("mods", "Mods", BuildModsTab());
            tabs.AddPage("console", "Console", BuildConsoleTab());
            tabs.AddPage("downloads", "Downloads", BuildDownloadsTab());
            tabs.AddPage("cache", "Cache", BuildCacheTab());
            tabs.AddPage("discord", "Discord", BuildDiscordTab());
            Controls.Add(tabs);

            ResumeLayout(true);
        }

        // ---- public surface ----

        /// <summary>The settings being edited. Setting it reloads the controls.</summary>
        public SettingsData Settings
        {
            get { return settings; }
            set
            {
                settings = value ?? AppHost.Settings;
                LoadSettings();
            }
        }

        /// <summary>
        /// False greys out the Discord tab with a note (design decision D5 recommends dropping Discord presence for
        /// the first Linux release). Default true.
        /// </summary>
        public bool DiscordAvailable
        {
            get { return discordAvailable; }
            set
            {
                discordAvailable = value;
                foreach (Control control in discordControls)
                {
                    control.Enabled = value;
                }
                labelDiscordNote.Visible = !value;
            }
        }

        public Func<string, string> Localizer
        {
            get { return localizer; }
            set { localizer = value; }
        }

        /// <summary>
        /// Re-captions the tabs, the grouped captions, the toggles, the path captions, the notes and the buttons from
        /// <see cref="Localizer"/> (ledger MW2-029, Settings part). Each caption falls back to its old en_US text.
        /// </summary>
        public void ApplyLanguage()
        {
            tabs.SetTitle("interface", PageUi.Text(localizer, "INTERFACE", "Interface"));
            tabs.SetTitle("mods", PageUi.Text(localizer, "MODS", "Mods"));
            tabs.SetTitle("console", PageUi.Text(localizer, "CONSOLE", "Console"));
            tabs.SetTitle("downloads", PageUi.Text(localizer, "DOWNLOADS", "Downloads"));
            tabs.SetTitle("cache", PageUi.Text(localizer, "CACHE", "Cache"));
            tabs.SetTitle("discord", PageUi.Text(localizer, "DISCORD", "Discord"));

            foreach (CaptionBinding caption in captions)
            {
                caption.Apply(caption.Compose());
            }
        }

        public void OnPageShown()
        {
            LoadSettings();
        }

        /// <summary>
        /// Selects a settings tab by its id: interface, mods, console, downloads, cache or discord. The old MainWindow
        /// ButtonDiscordPresence and ButtonInstallModsToUSB selected TabPageDiscord and TabPageMods (MainWindow.cs:717-730).
        /// An unknown or hidden id leaves the selection unchanged (PageTabs.SelectedId throws ArgumentException for those).
        /// </summary>
        public void SelectTab(string tabId)
        {
            if (string.IsNullOrEmpty(tabId) || tabs.Find(tabId) == null)
            {
                return;
            }
            try
            {
                tabs.SelectedId = tabId;
            }
            catch (ArgumentException)
            {
                // Hidden page: keep the current selection.
            }
        }

        /// <summary>Puts the language combo on the given language without raising <see cref="LanguageChanged"/>.</summary>
        public void SelectLanguage(string language)
        {
            bool wasLoading = loading;
            loading = true;
            try
            {
                int index = comboLanguage.Items.IndexOf(language ?? string.Empty);
                comboLanguage.SelectedIndex = index;
            }
            finally
            {
                loading = wasLoading;
            }
        }

        /// <summary>
        /// Copies every setting into its control (ledger MW2-032). The old code did not load InstallPackagesToUsbDevice
        /// (MW2-049); this one does. Does not write anything back and does not raise <see cref="SettingChanged"/>.
        /// </summary>
        public void LoadSettings()
        {
            if (settings == null)
            {
                return;
            }
            loading = true;
            try
            {
                foreach (ToggleBinding binding in toggles)
                {
                    binding.Box.Checked = binding.Get();
                }
                foreach (PathBinding binding in paths)
                {
                    binding.Box.Text = binding.Get() ?? string.Empty;
                }
                SelectLanguage(settings.Language);
            }
            finally
            {
                loading = false;
            }
        }

        // ---- captions ----

        /// <summary>The English text of a resource key (its old en_US text). A key with no entry gives the key itself, so a gap shows on screen.</summary>
        internal static string EnglishFor(string key)
        {
            string text;
            return EnglishByKey.TryGetValue(key, out text) ? text : key;
        }

        /// <summary>The caption for a key: the localizer's text, else the old en_US text. "&amp;&amp;" becomes "&amp;" because this page shows no mnemonics.</summary>
        internal static string LocalizedCaption(Func<string, string> localizer, string key)
        {
            return UnescapeMnemonic(PageUi.Text(localizer, key, EnglishFor(key)));
        }

        internal static string UnescapeMnemonic(string text)
        {
            return text == null ? null : text.Replace("&&", "&");
        }

        /// <summary>
        /// The base-directory note as the old app showed it at runtime (MainWindow.cs:4885): REFER_TO_BASE_DIRECTORY, a blank
        /// line, then DIRECTORIES_MUST_BE_WRITABLE. The designer-only %PLATFORM% and %CATEGORY% lines were overwritten there.
        /// </summary>
        internal static string BaseDirectoryNote(Func<string, string> localizer)
        {
            return LocalizedCaption(localizer, "REFER_TO_BASE_DIRECTORY") + "\r\n\r\n" + LocalizedCaption(localizer, "DIRECTORIES_MUST_BE_WRITABLE");
        }

        // Registers a caption and applies it now. key null: fixedText is used and never changes (no old resource key).
        // Otherwise the caption follows the language, through ApplyLanguage.
        private void Caption(string key, string fixedText, Action<string> apply)
        {
            if (key == null)
            {
                apply(fixedText);
                return;
            }
            Captioned(() => LocalizedCaption(localizer, key), apply);
        }

        private void Captioned(Func<string> compose, Action<string> apply)
        {
            CaptionBinding binding = new CaptionBinding();
            binding.Compose = compose;
            binding.Apply = apply;
            captions.Add(binding);
            apply(compose());
        }

        // ---- building helpers ----

        private static Panel NewTabPanel()
        {
            Panel panel = new Panel();
            panel.AutoScroll = true;
            panel.Padding = new Padding(8);
            return panel;
        }

        private static FlowLayoutPanel NewStack()
        {
            FlowLayoutPanel stack = new FlowLayoutPanel();
            stack.Dock = DockStyle.Top;
            stack.AutoSize = true;
            stack.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            stack.FlowDirection = FlowDirection.TopDown;
            stack.WrapContents = false;
            return stack;
        }

        private GroupBox NewGroup(FlowLayoutPanel stack, string key, string fixedText)
        {
            GroupBox group = new DarkGroupBox();
            Caption(key, fixedText, text => group.Text = text);
            // The group is sized from its content by FitGroup. GroupBox.AutoSize with a docked, auto-sized child did not grow on Mono,
            // so the groups were cut off below their first rows (b104). The old page (MainWindow.Designer.cs) was a flat list of rows with no group.
            group.AutoSize = false;
            group.Padding = new Padding(8);
            group.Margin = new Padding(0, 0, 0, 8);
            group.MinimumSize = new Size(520, 0);

            FlowLayoutPanel inner = new FlowLayoutPanel();
            inner.Dock = DockStyle.Top;
            inner.AutoSize = true;
            inner.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            inner.FlowDirection = FlowDirection.TopDown;
            inner.WrapContents = false;
            group.Controls.Add(inner);
            inner.Layout += delegate { FitGroup(group, inner); };
            inner.SizeChanged += delegate { FitGroup(group, inner); };
            inner.ControlAdded += delegate (object sender, ControlEventArgs e)
            {
                // A child can finish sizing after the inner list measured itself (a LinkLabel did), and the inner list then stays too short.
                e.Control.SizeChanged += delegate { FitGroup(group, inner); };
                e.Control.VisibleChanged += delegate { FitGroup(group, inner); };
                FitGroup(group, inner);
            };
            group.Size = new Size(520, 40);
            stack.Controls.Add(group);
            return group;
        }

        // Group height = the inner list's preferred height plus the group's own frame, title and padding. Width is at least 520.
        private static void FitGroup(GroupBox group, FlowLayoutPanel inner)
        {
            Size wanted = inner.GetPreferredSize(Size.Empty);
            // The preferred size can be stale while a child (a LinkLabel) is still sizing itself: also reach the lowest child's bottom edge.
            foreach (Control child in inner.Controls)
            {
                if (child.Visible)
                {
                    wanted.Height = Math.Max(wanted.Height, child.Bottom + child.Margin.Bottom);
                    wanted.Width = Math.Max(wanted.Width, child.Right + child.Margin.Right);
                }
            }
            int chromeHeight = group.Height - group.DisplayRectangle.Height;
            int chromeWidth = group.Width - group.DisplayRectangle.Width;
            int height = wanted.Height + chromeHeight;
            int width = Math.Max(520, wanted.Width + chromeWidth);
            if (group.Height != height || group.Width != width)
            {
                group.Size = new Size(width, height);
            }
        }

        private static FlowLayoutPanel InnerOf(GroupBox group)
        {
            return (FlowLayoutPanel)group.Controls[0];
        }

        private ToggleBinding AddToggle(GroupBox group, string key, string fixedText, string name, Func<bool> get, Action<bool> set)
        {
            ToggleBinding binding = new ToggleBinding();
            binding.Name = name;
            binding.Get = get;
            binding.Set = set;
            binding.Box = new DarkCheckBox();
            Caption(key, fixedText, text => binding.Box.Text = text);
            binding.Box.AutoSize = true;
            binding.Box.Margin = new Padding(3, 3, 3, 3);
            binding.Box.CheckedChanged += delegate { Toggle_Changed(binding); };
            InnerOf(group).Controls.Add(binding.Box);
            toggles.Add(binding);
            return binding;
        }

        // The old Toggled handlers just copied IsOn into the setting (MW2-037 to MW2-054, MW2-062).
        private void Toggle_Changed(ToggleBinding binding)
        {
            if (loading || settings == null)
            {
                return;
            }
            binding.Set(binding.Box.Checked);
            RaiseSettingChanged(binding.Name);
        }

        private PathBinding AddPath(GroupBox group, string key, string fixedText, string name, Func<string> get, Action<string> set,
            Func<string, string> normalize, bool withBrowse)
        {
            Label label = new Label();
            Caption(key, fixedText, text => label.Text = text);
            label.AutoSize = true;

            PathBinding binding = new PathBinding();
            binding.Name = name;
            binding.Get = get;
            binding.Set = set;
            binding.Normalize = normalize;
            binding.Box = new TextBox();
            binding.Box.Width = withBrowse ? 440 : 480;

            FlowLayoutPanel row = new FlowLayoutPanel();
            row.AutoSize = true;
            row.WrapContents = false;
            row.Margin = new Padding(0, 0, 0, 6);
            row.Controls.Add(binding.Box);

            if (withBrowse)
            {
                Button browse = new Button();
                browse.Text = "...";
                browse.Width = 36;
                browse.Click += delegate { Browse_Click(binding); };
                row.Controls.Add(browse);
            }
            else
            {
                // The old ButtonEdit had a commit button on the paths without a browse (MWD-258 to MWD-261, MainWindow.cs:5373-5422).
                // Its glyph is not in the port's icon set, so it is a text button (LABEL_OK), which the box shares its commit with.
                Button commit = new Button();
                commit.Text = "OK";
                commit.Width = 36;
                commit.Click += delegate { CommitPath(binding); };
                row.Controls.Add(commit);
            }

            // Commit when the user leaves the box or presses Enter (the old ButtonEdit commit button, MW2-058 to MW2-061).
            binding.Box.Validated += delegate { CommitPath(binding); };
            binding.Box.KeyDown += delegate (object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    CommitPath(binding);
                }
            };

            InnerOf(group).Controls.Add(label);
            InnerOf(group).Controls.Add(row);
            paths.Add(binding);
            return binding;
        }

        private void CommitPath(PathBinding binding)
        {
            if (loading || settings == null)
            {
                return;
            }
            string text = binding.Box.Text.Trim();
            if (text.Length == 0)
            {
                // Empty means "put the saved path back" (ledger MW2-058).
                binding.Box.Text = binding.Get() ?? string.Empty;
                return;
            }
            string value = binding.Normalize != null ? binding.Normalize(text) : text;
            binding.Box.Text = value;
            if (value == binding.Get())
            {
                return;
            }
            binding.Set(value);
            RaiseSettingChanged(binding.Name);
        }

        // Old MainWindow.cs:5335, 5347, 5359 passed LABEL_APP_DATA, LABEL_DOWNLOADS and LABEL_TEMP_FOLDER as the dialog
        // Description. Returns null for any other binding, which leaves the dialog without a description.
        private string BrowseDescription(string bindingName)
        {
            switch (bindingName)
            {
                case "PathAppData":
                    return PageUi.Text(localizer, "LABEL_APP_DATA", "App Data");
                case "PathDownloads":
                    return PageUi.Text(localizer, "LABEL_DOWNLOADS", "Downloads");
                case "PathTemp":
                    return PageUi.Text(localizer, "LABEL_TEMP_FOLDER", "Temp Folder");
                default:
                    return null;
            }
        }

        // Used by the ribbon Downloads Folder picker (ShellController.PickDownloadsFolder). Old MainWindow.cs:713 wrote the
        // picked path plus a trailing backslash into the Downloads box and nothing else; this does the same and does not commit.
        public void SetDownloadsPathText(string path)
        {
            PathBinding binding = paths.Find(delegate (PathBinding p) { return p.Name == "PathDownloads"; });
            if (binding == null || string.IsNullOrEmpty(path))
            {
                return;
            }
            binding.Box.Text = FolderPath(path);
        }

        // Folder browse (ledger MW2-055 to MW2-057).
        private void Browse_Click(PathBinding binding)
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.ShowNewFolderButton = true;
                string description = BrowseDescription(binding.Name);
                if (description != null)
                {
                    dialog.Description = description;
                }
                string current = binding.Box.Text;
                try
                {
                    if (current.Length > 0 && Directory.Exists(Environment.ExpandEnvironmentVariables(current)))
                    {
                        dialog.SelectedPath = Environment.ExpandEnvironmentVariables(current);
                    }
                }
                catch (Exception)
                {
                    // An odd path is not worth stopping for; the dialog opens at its default.
                }
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }
                binding.Box.Text = dialog.SelectedPath;
                CommitPath(binding);
            }
        }

        // Folder values end in one separator and have no doubled ones (the old code did this with backslashes).
        private static string FolderPath(string text)
        {
            char separator = Path.DirectorySeparatorChar;
            string doubled = separator.ToString() + separator;
            while (text.IndexOf(doubled, StringComparison.Ordinal) > 0)
            {
                text = text.Replace(doubled, separator.ToString());
            }
            return text.EndsWith(separator.ToString(), StringComparison.Ordinal) ? text : text + separator;
        }

        // Console paths keep the console's own separators. A PS3 folder ends in "/" (ledger MW2-058).
        private static string Ps3FolderPath(string text)
        {
            return text.EndsWith("/", StringComparison.Ordinal) ? text : text + "/";
        }

        private void RaiseSettingChanged(string name)
        {
            EventHandler<SettingChangedEventArgs> handler = SettingChanged;
            if (handler != null)
            {
                handler(this, new SettingChangedEventArgs(name));
            }
        }

        // A note label. Its text is set by the caller through Caption or Captioned, so it follows the language.
        private static Label NewNote()
        {
            Label label = new Label();
            label.AutoSize = true;
            label.MaximumSize = new Size(500, 0);
            label.Margin = new Padding(3, 0, 3, 6);
            return label;
        }

        // ---- tabs ----

        // Interface (ledger MW2-027 to MW2-031, MW2-037 to MW2-045)
        private Control BuildInterfaceTab()
        {
            Panel panel = NewTabPanel();
            FlowLayoutPanel stack = NewStack();

            GroupBox language = NewGroup(stack, "LANGUAGE", null);
            Label labelLanguage = new Label();
            Caption("LANGUAGE", null, text => labelLanguage.Text = text);
            labelLanguage.AutoSize = true;
            comboLanguage.DropDownStyle = ComboBoxStyle.DropDownList;
            comboLanguage.Width = 240;
            foreach (string name in Languages)
            {
                comboLanguage.Items.Add(name);
            }
            comboLanguage.SelectedIndexChanged += ComboLanguage_SelectedIndexChanged;
            Caption("HELP_TRANSLATE", null, text => linkTranslate.Text = text);
            linkTranslate.AutoSize = true;
            linkTranslate.Padding = new Padding(0, 0, 0, 4); // Mono sized the link too short and cut the descenders of its text
            linkTranslate.LinkClicked += LinkTranslate_LinkClicked;
            InnerOf(language).Controls.Add(labelLanguage);
            InnerOf(language).Controls.Add(comboLanguage);
            InnerOf(language).Controls.Add(linkTranslate);

            GroupBox customization = NewGroup(stack, "CUSTOMIZATION", null);
            AddToggle(customization, "USE_FORMATTED_FILE_SIZES", null, "UseFormattedFileSizes",
                () => settings.UseFormattedFileSizes, v => settings.UseFormattedFileSizes = v);
            AddToggle(customization, "USE_RELATIVE_TIMES", null, "UseRelativeTimes",
                () => settings.UseRelativeTimes, v => settings.UseRelativeTimes = v);

            GroupBox automation = NewGroup(stack, "AUTOMATION", null);
            // Designer-only text (MainWindow.Designer.cs LabelSettingsAlwaysShowGamePlaying): the old app has no resource key for it.
            AddToggle(automation, null, "Always show current game playing", "AlwaysShowCurrentGamePlaying",
                () => settings.AlwaysShowCurrentGamePlaying, v => settings.AlwaysShowCurrentGamePlaying = v);
            AddToggle(automation, "SHOW_GAMES_IN_EXTERNAL_DEVICES", null, "ShowGamesFromExternalDevices",
                () => settings.ShowGamesFromExternalDevices, v => settings.ShowGamesFromExternalDevices = v);
            AddToggle(automation, "AUTO_DETECT_GAME_TITLES", null, "AutoDetectGameTitles",
                () => settings.AutoDetectGameTitles, v => settings.AutoDetectGameTitles = v);
            AddToggle(automation, "AUTO_LOAD_DIRECTORY_LISTINGS", null, "AutoLoadDirectoryListings",
                () => settings.AutoLoadDirectoryListings, v => settings.AutoLoadDirectoryListings = v);
            AddToggle(automation, "REMEMBER_CONSOLE_DIRECTORY_PATH", null, "RememberConsolePath",
                () => settings.RememberConsolePath, v => settings.RememberConsolePath = v);
            AddToggle(automation, "REMEMBER_LOCAL_DIRECTORY_PATH", null, "RememberLocalPath",
                () => settings.RememberLocalPath, v => settings.RememberLocalPath = v);
            AddToggle(automation, "AUTO_DETECT_GAME_REGIONS", null, "AutoDetectGameRegions",
                () => settings.AutoDetectGameRegions, v => settings.AutoDetectGameRegions = v);

            panel.Controls.Add(stack);
            return panel;
        }

        // Mods (ledger MW2-046 to MW2-054). The grouping of the last four is this port's own.
        private Control BuildModsTab()
        {
            Panel panel = NewTabPanel();
            FlowLayoutPanel stack = NewStack();

            // "Transferring Files" is the old designer header (MainWindow.Designer.cs LabelSettingsTransferringFiles), no resource key.
            GroupBox transfer = NewGroup(stack, null, "Transferring Files");
            AddToggle(transfer, "INSTALL_MODS_TO_LOCAL_USB", null, "InstallGameModsToUsbDevice",
                () => settings.InstallGameModsToUsbDevice, v => settings.InstallGameModsToUsbDevice = v);
            AddToggle(transfer, "INSTALL_HOMEBREW_TO_LOCAL_USB", null, "InstallHomebrewToUsbDevice",
                () => settings.InstallHomebrewToUsbDevice, v => settings.InstallHomebrewToUsbDevice = v);
            AddToggle(transfer, "INSTALL_RESOURCES_TO_LOCAL_USB", null, "InstallResourcesToUsbDevice",
                () => settings.InstallResourcesToUsbDevice, v => settings.InstallResourcesToUsbDevice = v);
            AddToggle(transfer, "INSTALL_PACKAGES_TO_LOCAL_USB", null, "InstallPackagesToUsbDevice",
                () => settings.InstallPackagesToUsbDevice, v => settings.InstallPackagesToUsbDevice = v);
            AddToggle(transfer, "INSTALL_GAME_SAVES_TO_LOCAL_USB", null, "InstallGameSavesToUsbDevice",
                () => settings.InstallGameSavesToUsbDevice, v => settings.InstallGameSavesToUsbDevice = v);

            // "Installing" has no old resource key and no old designer label: this port's own group.
            // The old Mods tab has one section, "Transferring Files" (LabelSettingsTransferringFiles, MainWindow.Designer.cs:6296); the
            // four install-rule toggles below it sit in that same section (y 250-349). No separate "Installing" heading exists in the old app.
            GroupBox installing = transfer;
            AddToggle(installing, "AUTO_DELETE_FILES_AFTER_INSTALLING", null, "CleanUpLocalFilesAfterInstalling",
                () => settings.CleanUpLocalFilesAfterInstalling, v => settings.CleanUpLocalFilesAfterInstalling = v);
            AddToggle(installing, "REMEMBER_GAME_REGIONS_WHEN_INSTALLING", null, "RememberGameRegions",
                () => settings.RememberGameRegions, v => settings.RememberGameRegions = v);
            AddToggle(installing, "ALWAYS_BACKUP_GAME_FILES", null, "AlwaysBackupGameFiles",
                () => settings.AlwaysBackupGameFiles, v => settings.AlwaysBackupGameFiles = v);
            ToggleBinding forceInstall = AddToggle(installing, "LABEL_INSTALL_IGNORE_REGIONS", null, "IgnoreSupportedRegionsAndForceInstall",
                () => settings.IgnoreSupportedRegionsAndForceInstall, v => settings.IgnoreSupportedRegionsAndForceInstall = v);
            forceInstallTip.SetToolTip(forceInstall.Box, TooltipTexts.ForceInstallUnsupportedRegions);
            // No note under this toggle: the old app had none (only the LABEL_INSTALL_IGNORE_REGIONS caption).

            panel.Controls.Add(stack);
            return panel;
        }

        // Console (ledger MW2-058 to MW2-061). The old boxes had a commit button; here the value is committed when the box is left.
        private Control BuildConsoleTab()
        {
            Panel panel = NewTabPanel();
            FlowLayoutPanel stack = NewStack();

            GroupBox ps3 = NewGroup(stack, null, "PlayStation 3");
            AddPath(ps3, "PACKAGES_INSTALL_FILE_PATH", null, "PackageInstallPathPS3",
                () => settings.PackageInstallPathPS3, v => settings.PackageInstallPathPS3 = v, Ps3FolderPath, false);

            // The PS4 default is a file name template ("{TitleId}/{Name}-{Version}.pkg"), so no trailing slash is forced here.
            GroupBox ps4 = NewGroup(stack, null, "PlayStation 4");
            AddPath(ps4, "PACKAGES_INSTALL_FILE_PATH", null, "PackageInstallPathPS4",
                () => settings.PackageInstallPathPS4, v => settings.PackageInstallPathPS4 = v, null, false);

            GroupBox xbox = NewGroup(stack, null, "Xbox 360");
            AddPath(xbox, "LAUNCH_FILE_PATH", null, "LaunchIniFilePath",
                () => settings.LaunchIniFilePath, v => settings.LaunchIniFilePath = v,
                text => XboxPathNormaliser.NormaliseHddPrefix(text, settings.AuroraFolderPath), false);
            // "Aurora Folder Path" is designer-only text (MainWindow.Designer.cs LabelSettingsAuroraPath): no resource key.
            AddPath(xbox, null, "Aurora Folder Path", "AuroraFolderPath",
                () => settings.AuroraFolderPath, v => settings.AuroraFolderPath = v,
                text => XboxPathNormaliser.NormaliseHddPrefix(text, text), false);

            panel.Controls.Add(stack);
            return panel;
        }

        // Downloads (ledger MW2-055 to MW2-057)
        private Control BuildDownloadsTab()
        {
            Panel panel = NewTabPanel();
            FlowLayoutPanel stack = NewStack();

            GroupBox locations = NewGroup(stack, null, "Locations");
            AddPath(locations, "LABEL_APP_DATA", null, "PathAppData",
                () => settings.PathAppData, v => settings.PathAppData = v, FolderPath, true);
            AddPath(locations, "LABEL_DOWNLOADS", null, "PathDownloads",
                () => settings.PathDownloads, v => settings.PathDownloads = v, FolderPath, true);
            AddPath(locations, "LABEL_TEMP_FOLDER", null, "PathTemp",
                () => settings.PathTemp, v => settings.PathTemp = v, FolderPath, true);
            // The old runtime note (MainWindow.cs:4885), not the designer text: see BaseDirectoryNote.
            Label note = NewNote();
            Captioned(() => BaseDirectoryNote(localizer), text => note.Text = text);
            InnerOf(locations).Controls.Add(note);

            panel.Controls.Add(stack);
            return panel;
        }

        // Cache (ledger MW2-062, MW2-063)
        private Control BuildCacheTab()
        {
            Panel panel = NewTabPanel();
            FlowLayoutPanel stack = NewStack();

            // Group title: the old app's runtime text for this header is CLEAR_CACHE, which replaced LOCAL_CACHE
            // (MainWindow.cs:4888 then 4891). The designer header was "Local Cache" (Designer.cs 7895).
            GroupBox cache = NewGroup(stack, "CLEAR_CACHE", null);
            AddToggle(cache, "CLEAR_LOCAL_CACHE_ON_CLOSE", null, "ClearCacheOnClose",
                () => settings.ClearCacheOnClose, v => settings.ClearCacheOnClose = v);
            buttonClearCache.UseMnemonic = false;
            buttonClearCache.AutoSize = true;
            Caption("CLEAR_CACHE_RESTART", null, text => buttonClearCache.Text = text);
            buttonClearCache.Click += ButtonClearCache_Click;
            InnerOf(cache).Controls.Add(buttonClearCache);

            panel.Controls.Add(stack);
            return panel;
        }

        // Discord (ledger MW2-064, MW2-065)
        private Control BuildDiscordTab()
        {
            Panel panel = NewTabPanel();
            FlowLayoutPanel stack = NewStack();

            GroupBox discord = NewGroup(stack, "RICH_PRESENCE", null);
            // Designer-only text (MainWindow.Designer.cs LabelSettingsAlwaysShowPrecense): no resource key.
            togglePresence = AddToggle(discord, null, "Always show presence for ModDeck", "AlwaysShowPresence",
                () => settings.AlwaysShowPresence, v => settings.AlwaysShowPresence = v);
            toggleShowGame = AddToggle(discord, "SHOW_CURRENT_GAME_PLAYING", null, "ShowCurrentGamePlaying",
                () => settings.ShowCurrentGamePlaying, v => settings.ShowCurrentGamePlaying = v);

            // These two toggles are coupled, so they get their own handlers on top of the plain one.
            togglePresence.Box.CheckedChanged += TogglePresence_CheckedChanged;
            toggleShowGame.Box.CheckedChanged += ToggleShowGame_CheckedChanged;

            // Port-only note (no old text). Shown when DiscordAvailable is false.
            Caption(null, "Discord presence is not available in this build.", text => labelDiscordNote.Text = text);
            labelDiscordNote.AutoSize = true;
            labelDiscordNote.Visible = false;
            InnerOf(discord).Controls.Add(labelDiscordNote);

            discordControls.Add(togglePresence.Box);
            discordControls.Add(toggleShowGame.Box);

            panel.Controls.Add(stack);
            return panel;
        }

        // ---- handlers ----

        private void ComboLanguage_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (loading || comboLanguage.SelectedIndex < 0)
            {
                return;
            }
            string language = comboLanguage.SelectedItem as string;
            EventHandler<ItemEventArgs<string>> handler = LanguageChanged;
            if (handler != null && language != null)
            {
                handler(this, new ItemEventArgs<string>(language));
            }
        }

        private void LinkTranslate_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            EventHandler<ItemEventArgs<string>> handler = LinkRequested;
            if (handler != null)
            {
                handler(this, new ItemEventArgs<string>(CrowdinUrl));
            }
        }

        // MW2-064: presence off also turns "show current game" off. The plain toggle handler has already written the
        // presence value by the time this runs, so only the knock-on is handled here.
        private void TogglePresence_CheckedChanged(object sender, EventArgs e)
        {
            if (loading || settings == null)
            {
                return;
            }
            if (!togglePresence.Box.Checked && toggleShowGame.Box.Checked)
            {
                SetSilently(toggleShowGame, false);
            }
            RaiseDiscordChanged();
        }

        // MW2-065: "show current game" on forces presence on.
        private void ToggleShowGame_CheckedChanged(object sender, EventArgs e)
        {
            if (loading || settings == null)
            {
                return;
            }
            if (toggleShowGame.Box.Checked && !togglePresence.Box.Checked)
            {
                SetSilently(togglePresence, true);
            }
            RaiseDiscordChanged();
        }

        // Changes a toggle and its setting without running its handlers again.
        private void SetSilently(ToggleBinding binding, bool value)
        {
            bool wasLoading = loading;
            loading = true;
            try
            {
                binding.Box.Checked = value;
                binding.Set(value);
            }
            finally
            {
                loading = wasLoading;
            }
            RaiseSettingChanged(binding.Name);
        }

        private void RaiseDiscordChanged()
        {
            EventHandler handler = DiscordSettingsChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        // D-57 / D-232: confirm before Clear & Restart. The prompt was the port's own (settings-parity fix1 removed it; 3.19 mw2 partials kept it removed).
        // ToolFormSupport.Confirm answers no when NonBlockingErrors is true, so smoke and self-check never clear the cache.
        private void ButtonClearCache_Click(object sender, EventArgs e)
        {
            if (!ArisenStudio.Forms.Tools.ToolFormSupport.Confirm(this, "Clear & Restart", "Clear the local cache and restart ModDeck?"))
            {
                return;
            }

            EventHandler handler = ClearCacheRequested;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }
    }
}

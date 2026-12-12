using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using ArisenStudio.Controls;

namespace ArisenStudio.Shell
{
    /// <summary>
    /// Populates the ModDeck compact command deck (Home and Tools tabs) and the right-aligned header strip.
    /// Keeps every RibbonCommandIds entry registered so Find, SetCaption, SetEnabled, SetVisible, SetChecked,
    /// ApplyConsoleState, and CommandInvoked work unchanged.
    /// </summary>
    internal sealed class RibbonBar
    {
        private readonly ActionStrip _strip;
        private readonly Dictionary<string, ToolStripItem> _items = new Dictionary<string, ToolStripItem>();
        private readonly ToolStripItem[] _psTools;
        private readonly ToolStripItem[] _xboxTools;
        private readonly ToolStripItem[] _webManItems;
        private readonly ToolStripItem[] _xbdmItems;
        private Control _moddingGroup;
        private Control _webManGroup;
        private Control _xbdmGroup;
        private readonly RibbonHost _host;
        private ToolStrip _group;

        /// <summary>Single-strip mode for callers that pass an ActionStrip without a RibbonHost.</summary>
        public RibbonBar(ActionStrip strip) : this(strip, null)
        {
        }

        /// <summary>Main window mode: populates the RibbonHost command deck and header strip.</summary>
        public RibbonBar(RibbonHost host) : this(host == null ? null : host.HeaderStrip, host)
        {
        }

        private RibbonBar(ActionStrip strip, RibbonHost host)
        {
            if (strip == null)
            {
                throw new ArgumentNullException("strip");
            }
            _strip = strip;
            _host = host;
            _group = _strip;

            if (_host == null)
            {
                _strip.ImageScalingSize = new Size(18, 18);
            }

            // Home > Connection: Connect Console is the primary Signal Vermilion CTA pill.
            _group = Group(RibbonHost.HomeTab, "Connection");
            ToolStripButton connect = AddPrimaryButton(RibbonCommandIds.ConnectConsole, "Connect Console");
            _ = connect;
            ToolStripButton disconnect = AddButton(RibbonCommandIds.DisconnectConsole, "Disconnect", ActionAlign.Left);
            disconnect.Enabled = false;
            if (_host == null)
            {
                _ = _strip.Items.Add(new ToolStripSeparator());
            }

            // Home > Console Profiles: Change Profile direct + Profiles dropdown menu for management actions.
            _group = Group(RibbonHost.HomeTab, "Console Profiles");
            AddButton(RibbonCommandIds.ChangeProfile, "Change Profile", ActionAlign.Left);
            ToolStripDropDownButton profilesMenu = AddMenu(RibbonCommandIds.MenuConsoleProfiles, "Profiles");
            _ = AddItem(profilesMenu, RibbonCommandIds.AddNewProfile, "Add New Profile", false);
            _ = AddItem(profilesMenu, RibbonCommandIds.EditProfiles, "Edit Profiles", false);
            _ = AddItem(profilesMenu, RibbonCommandIds.ScanXboxConsoles, "Scan Xbox Consoles", false);

            // Home > Quick Settings: key everyday actions direct + Quick Settings dropdown for secondary items.
            _group = Group(RibbonHost.HomeTab, "Quick Settings");
            AddButton(RibbonCommandIds.DownloadsFolder, "Downloads", ActionAlign.Left);
            AddCheckButton(RibbonCommandIds.InstallModsToUsb, "Install to USB");
            AddButton(RibbonCommandIds.SetupWizard, "Setup Wizard", ActionAlign.Left);
            ToolStripDropDownButton quickMenu = AddMenu(RibbonCommandIds.MenuQuickSettings, "More");
            _ = AddItem(quickMenu, RibbonCommandIds.DiscordPresence, "Discord Presence", true);
            _ = AddItem(quickMenu, RibbonCommandIds.AdvancedSettings, "Advanced Settings", false);
            _ = quickMenu.DropDownItems.Add(new ToolStripSeparator());
            _ = AddItem(quickMenu, RibbonCommandIds.HowToGuides, "How-To Guides", false);

            // Home > Help: clean dropdown holding support & diagnostics actions.
            _group = Group(RibbonHost.HomeTab, "Help");
            ToolStripDropDownButton helpMenu = AddMenu(RibbonCommandIds.MenuHelp, "Help");
            _ = AddItem(helpMenu, RibbonCommandIds.About, "About ModDeck", false);
            _ = AddItem(helpMenu, RibbonCommandIds.CheckForUpdates, "Check for Updates", false);
            _ = helpMenu.DropDownItems.Add(new ToolStripSeparator());
            _ = AddItem(helpMenu, RibbonCommandIds.OpenLogFile, "Open Log File", false);
            _ = AddItem(helpMenu, RibbonCommandIds.OpenLogFolder, "Open Log Folder", false);
            _ = helpMenu.DropDownItems.Add(new ToolStripSeparator());
            _ = AddItem(helpMenu, RibbonCommandIds.RequestMods, "Request Mods", false);
            _ = AddItem(helpMenu, RibbonCommandIds.SendFeedback, "Send Feedback", false);

            // Tools > Modding Tools: compact horizontal buttons for the active console platform.
            _group = Group(RibbonHost.ToolsTab, "Modding Tools");
            _moddingGroup = GroupPanel();
            ToolStripButton psUpdates = AddToolButton(RibbonCommandIds.ToolsPsGameUpdates, "Updates");
            ToolStripButton psBackup = AddToolButton(RibbonCommandIds.ToolsPsBackupFilesManager, "Backups");
            ToolStripButton psPackage = AddToolButton(RibbonCommandIds.ToolsPsPackageManager, "Packages");
            ToolStripButton psConsole = AddToolButton(RibbonCommandIds.ToolsPsConsoleManager, "Console");
            ToolStripButton psRegions = AddToolButton(RibbonCommandIds.ToolsPsGameRegions, "Regions");
            ToolStripButton psBoot = AddToolButton(RibbonCommandIds.ToolsPsBootPluginsEditor, "Plugins");
            ToolStripButton xResigner = AddToolButton(RibbonCommandIds.ToolsXboxGameSaveResigner, "Resigner");
            ToolStripButton xHdKey = AddToolButton(RibbonCommandIds.ToolsXboxHdKey, "HD Key");
            ToolStripButton xLauncher = AddToolButton(RibbonCommandIds.ToolsXboxGamesLauncher, "Launcher");
            ToolStripButton xModules = AddToolButton(RibbonCommandIds.ToolsXboxModuleLoader, "Modules");
            ToolStripButton xXuid = AddToolButton(RibbonCommandIds.ToolsXboxXuidSpoofer, "XUID");
            ToolStripButton xDash = AddToolButton(RibbonCommandIds.ToolsXboxDashlaunchEditor, "Dashlaunch");
            _psTools = new ToolStripItem[] { psUpdates, psBackup, psPackage, psConsole, psRegions, psBoot };
            _xboxTools = new ToolStripItem[] { xResigner, xHdKey, xLauncher, xModules, xXuid, xDash };

            // Tools > webMAN Commands
            _group = Group(RibbonHost.ToolsTab, "webMAN Commands");
            _webManGroup = GroupPanel();
            ToolStripDropDownButton psPower = AddMenu(RibbonCommandIds.ToolsPsPower, "Power");
            _ = AddItem(psPower, RibbonCommandIds.ToolsPsPowerShutdown, "Shutdown", false);
            _ = AddItem(psPower, RibbonCommandIds.ToolsPsPowerRestart, "Restart", false);
            _ = psPower.DropDownItems.Add(new ToolStripSeparator());
            _ = AddItem(psPower, RibbonCommandIds.ToolsPsPowerSoftReboot, "Soft Reboot", false);
            _ = AddItem(psPower, RibbonCommandIds.ToolsPsPowerHardReboot, "Hard Reboot", false);
            _ = AddItem(psPower, RibbonCommandIds.ToolsPsPowerQuickReboot, "Quick Reboot", false);
            ToolStripDropDownButton psGames = AddMenu(RibbonCommandIds.ToolsPsGames, "Games");
            _ = AddItem(psGames, RibbonCommandIds.ToolsPsGamesOpenGui, "Launcher (GUI)", false);
            _ = psGames.DropDownItems.Add(new ToolStripSeparator());
            _ = AddItem(psGames, RibbonCommandIds.ToolsPsGamesMountBd, "Mount BD", false);
            _ = AddItem(psGames, RibbonCommandIds.ToolsPsGamesMountIso, "Mount ISO", false);
            _ = AddItem(psGames, RibbonCommandIds.ToolsPsGamesMountPsn, "Mount PSN", false);
            _ = AddItem(psGames, RibbonCommandIds.ToolsPsGamesUnmount, "Unmount", false);
            _ = psGames.DropDownItems.Add(new ToolStripSeparator());
            _ = AddItem(psGames, RibbonCommandIds.ToolsPsGamesLaunchGame, "Launch", false);
            ToolStripButton psScreenshot = AddButton(RibbonCommandIds.ToolsPsScreenshot, "Screenshot", ActionAlign.Left);
            ToolStripButton psNotify = AddButton(RibbonCommandIds.ToolsPsNotifyMessage, "Notify", ActionAlign.Left);
            ToolStripButton psVirtual = AddButton(RibbonCommandIds.ToolsPsVirtualController, "Controller", ActionAlign.Left);
            _webManItems = new ToolStripItem[] { psPower, psGames, psScreenshot, psNotify, psVirtual };

            // Tools > XBDM Commands
            _group = Group(RibbonHost.ToolsTab, "XBDM Commands");
            _xbdmGroup = GroupPanel();
            ToolStripDropDownButton xPower = AddMenu(RibbonCommandIds.ToolsXboxPower, "Power");
            _ = AddItem(xPower, RibbonCommandIds.ToolsXboxPowerShutdown, "Shutdown", false);
            _ = AddItem(xPower, RibbonCommandIds.ToolsXboxPowerSoftReboot, "Soft Reboot", false);
            _ = AddItem(xPower, RibbonCommandIds.ToolsXboxPowerHardReboot, "Hard Reboot", false);
            ToolStripButton xTake = AddButton(RibbonCommandIds.ToolsXboxTakeScreenshot, "Screenshot", ActionAlign.Left);
            ToolStripButton xNeighborhood = AddButton(RibbonCommandIds.ToolsXboxNeighborhoodEditor, "Neighborhood", ActionAlign.Left);
            ToolStripButton xNotify = AddButton(RibbonCommandIds.ToolsXboxNotifyMessage, "Notify", ActionAlign.Left);
            _xbdmItems = new ToolStripItem[] { xPower, xTake, xNeighborhood, xNotify };

            // Header bar right-aligned utilities: quiet Donate button and hidden Update CTA.
            ToolStripButton donate = AddButton(RibbonCommandIds.HeaderDonate, "Support Project", ActionAlign.Right);
            donate.Tag = RibbonHost.GhostButtonTag;
            donate.ForeColor = OldDarkSkin.TextMuted;

            ToolStripButton update = AddButton(RibbonCommandIds.HeaderUpdate, "Update Available", ActionAlign.Right);
            update.Tag = RibbonHost.PrimaryButtonTag;
            update.Visible = false;

            int withIcon = 0;
            foreach (KeyValuePair<string, ToolStripItem> entry in _items)
            {
                if (entry.Value.Image != null)
                {
                    withIcon++;
                }
            }
            Console.WriteLine("RIBBON-ICONS set=" + withIcon + " total=" + _items.Count);
        }

        public event EventHandler<RibbonCommandEventArgs> CommandInvoked;

        public ToolStripItem Find(string id)
        {
            ToolStripItem item;
            return id != null && _items.TryGetValue(id, out item) ? item : null;
        }

        public bool SetCaption(string id, string caption)
        {
            ToolStripItem item = Find(id);
            if (item == null)
            {
                return false;
            }
            item.Text = caption ?? string.Empty;
            return true;
        }

        public bool SetEnabled(string id, bool enabled)
        {
            ToolStripItem item = Find(id);
            if (item == null)
            {
                return false;
            }
            item.Enabled = enabled;
            return true;
        }

        public bool SetVisible(string id, bool visible)
        {
            ToolStripItem item = Find(id);
            if (item == null)
            {
                return false;
            }
            item.Visible = visible;
            return true;
        }

        public bool SetChecked(string id, bool isChecked)
        {
            ToolStripItem item = Find(id);
            ToolStripButton button = item as ToolStripButton;
            if (button != null && button.CheckOnClick)
            {
                button.Checked = isChecked;
                return true;
            }
            ToolStripMenuItem menuItem = item as ToolStripMenuItem;
            if (menuItem == null || !menuItem.CheckOnClick)
            {
                return false;
            }
            menuItem.Checked = isChecked;
            return true;
        }

        public void SetUpdateAvailable(bool available)
        {
            _ = SetVisible(RibbonCommandIds.HeaderUpdate, available);
        }

        public void SetConnected(bool connected)
        {
            _ = SetCaption(RibbonCommandIds.ConnectConsole, connected ? "Reconnect Console" : "Connect Console");
            _ = SetEnabled(RibbonCommandIds.DisconnectConsole, connected);
        }

        public void ApplyConsoleState(Platform? platform, bool connected, bool webManInstalled)
        {
            RibbonConsoleState state = RibbonConsoleStateTable.For(platform, connected, webManInstalled);

            _ = SetVisible(RibbonCommandIds.ScanXboxConsoles, state.ScanXboxVisible);

            foreach (ToolStripItem item in _psTools)
            {
                item.Visible = RibbonConsoleStateTable.ToolVisible(state.ModdingMenuVisible, state.PsToolsVisible);
                item.Enabled = state.PsToolsEnabled;
            }
            _items[RibbonCommandIds.ToolsPsBootPluginsEditor].Enabled = state.BootPluginsEnabled;

            foreach (ToolStripItem item in _xboxTools)
            {
                item.Visible = RibbonConsoleStateTable.ToolVisible(state.ModdingMenuVisible, state.XboxToolsVisible);
                item.Enabled = state.XboxToolsEnabled;
            }
            _items[RibbonCommandIds.ToolsXboxGameSaveResigner].Enabled = state.GameSaveResignerEnabled;

            foreach (ToolStripItem item in _webManItems)
            {
                item.Visible = state.WebManVisible;
                item.Enabled = state.WebManEnabled;
            }

            foreach (ToolStripItem item in _xbdmItems)
            {
                item.Visible = state.XbdmVisible;
                item.Enabled = state.XbdmEnabled;
            }

            SetGroupVisible(_moddingGroup, state.ModdingMenuVisible);
            SetGroupVisible(_webManGroup, state.WebManVisible);
            SetGroupVisible(_xbdmGroup, state.XbdmVisible);
        }

        private Control GroupPanel()
        {
            return _host != null && _group != null ? _group.Parent : null;
        }

        private static void SetGroupVisible(Control group, bool visible)
        {
            if (group != null)
            {
                group.Visible = visible;
            }
        }

        private ToolStripButton AddPrimaryButton(string id, string text)
        {
            ToolStripButton button = new ToolStripButton
            {
                Name = id,
                Text = text,
                Tag = RibbonHost.PrimaryButtonTag,
                Image = RibbonIcons.GetConnectPrimary() ?? RibbonIcons.Get(id),
                Margin = new Padding(2, 0, 4, 0),
                Padding = new Padding(8, 2, 10, 2),
                Alignment = ToolStripItemAlignment.Left,
                ImageScaling = ToolStripItemImageScaling.None,
                TextImageRelation = TextImageRelation.ImageBeforeText
            };
            button.DisplayStyle = button.Image != null ? ToolStripItemDisplayStyle.ImageAndText : ToolStripItemDisplayStyle.Text;
            button.Click += OnItemClick;
            ToolStrip target = _group ?? _strip;
            _ = target.Items.Add(button);
            _items[id] = button;
            return button;
        }

        private ToolStripButton AddButton(string id, string text, ActionAlign align)
        {
            Image icon = align == ActionAlign.Right ? null : RibbonIcons.Get(id);
            ToolStripButton button = new ToolStripButton
            {
                Name = id,
                Text = text,
                Image = icon,
                Margin = new Padding(1, 0, 2, 0),
                Padding = new Padding(7, 2, 8, 2),
                Alignment = align == ActionAlign.Left ? ToolStripItemAlignment.Left : ToolStripItemAlignment.Right,
                TextImageRelation = TextImageRelation.ImageBeforeText,
                ImageScaling = ToolStripItemImageScaling.None
            };
            button.DisplayStyle = button.Image != null ? ToolStripItemDisplayStyle.ImageAndText : ToolStripItemDisplayStyle.Text;
            button.Click += OnItemClick;
            ToolStrip target = align == ActionAlign.Right ? _strip : (_group ?? _strip);
            _ = target.Items.Add(button);
            _items[id] = button;
            return button;
        }

        private ToolStripButton AddToolButton(string id, string text)
        {
            ToolStripButton button = AddButton(id, text, ActionAlign.Left);
            button.Padding = new Padding(4, 2, 5, 2);
            button.Margin = new Padding(0, 0, 2, 0);
            return button;
        }

        private ToolStripButton AddCheckButton(string id, string text)
        {
            ToolStripButton button = AddButton(id, text, ActionAlign.Left);
            button.CheckOnClick = true;
            return button;
        }

        private ToolStripDropDownButton AddMenu(string id, string text)
        {
            Image icon = RibbonIcons.Get(id);
            ToolStripDropDownButton menu = new ToolStripDropDownButton
            {
                Name = id,
                Text = text,
                Image = icon,
                DisplayStyle = icon != null ? ToolStripItemDisplayStyle.ImageAndText : ToolStripItemDisplayStyle.Text,
                TextImageRelation = TextImageRelation.ImageBeforeText,
                ImageScaling = ToolStripItemImageScaling.None,
                Margin = new Padding(1, 0, 2, 0),
                Padding = new Padding(7, 2, 6, 2),
                Alignment = ToolStripItemAlignment.Left
            };
            menu.DropDown.BackColor = OldDarkSkin.Panel;
            menu.DropDown.ForeColor = OldDarkSkin.Text;
            menu.DropDown.Renderer = new RibbonHost.BorderlessRenderer();
            ToolStrip target = _group ?? _strip;
            _ = target.Items.Add(menu);
            _items[id] = menu;
            return menu;
        }

        private ToolStrip Group(string tab, string caption)
        {
            if (_host == null)
            {
                return _strip;
            }

            return _host.AddGroup(tab, caption) ?? _strip;
        }

        private ToolStripMenuItem AddItem(ToolStripDropDownItem parent, string id, string text, bool isCheck)
        {
            ToolStripMenuItem item = new ToolStripMenuItem
            {
                Name = id,
                Text = text,
                Image = RibbonIcons.Get(id),
                ImageScaling = ToolStripItemImageScaling.None,
                CheckOnClick = isCheck,
                BackColor = OldDarkSkin.Panel,
                ForeColor = OldDarkSkin.Text
            };
            item.Click += OnItemClick;
            _ = parent.DropDownItems.Add(item);
            _items[id] = item;
            return item;
        }

        private void OnItemClick(object sender, EventArgs e)
        {
            ToolStripItem item = sender as ToolStripItem;
            if (item == null)
            {
                return;
            }
            ToolStripButton button = item as ToolStripButton;
            ToolStripMenuItem menuItem = item as ToolStripMenuItem;
            bool isCheck = (button != null && button.CheckOnClick) || (menuItem != null && menuItem.CheckOnClick);
            bool isChecked = button != null ? button.Checked : menuItem != null && menuItem.Checked;
            EventHandler<RibbonCommandEventArgs> handler = CommandInvoked;
            if (handler != null)
            {
                handler(this, new RibbonCommandEventArgs(item.Name, item.Text, isCheck, isCheck && isChecked));
            }
        }
    }
}

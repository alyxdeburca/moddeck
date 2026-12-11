using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;

namespace ArisenStudio.Shell
{
    /// <summary>
    /// Icons for the ribbon commands. The SVG sources are in Forms/Ribbon/Icons (drawn for this port), rendered to 32 px PNG
    /// files in Resources/Icons and embedded as ArisenStudio.Icons.ribbon-*-32.png (the same pattern as Forms/Pages/PageIcons.cs).
    /// A command without an icon (or a resource that is not embedded) gives null, and the ribbon shows the caption only.
    /// </summary>
    internal static class RibbonIcons
    {
        private const string Namespace = "ArisenStudio.Icons.";

        private static readonly Dictionary<string, string> files = new Dictionary<string, string>
        {
            { RibbonCommandIds.ConnectConsole, "ribbon-connect-32.png" },
            { RibbonCommandIds.DisconnectConsole, "ribbon-disconnect-32.png" },
            { RibbonCommandIds.AddNewProfile, "ribbon-add-profile-32.png" },
            { RibbonCommandIds.EditProfiles, "ribbon-edit-profiles-32.png" },
            { RibbonCommandIds.ChangeProfile, "ribbon-change-profile-32.png" },
            { RibbonCommandIds.ScanXboxConsoles, "ribbon-scan-xbox-32.png" },
            { RibbonCommandIds.HowToGuides, "ribbon-how-to-32.png" },
            { RibbonCommandIds.SetupWizard, "ribbon-setup-wizard-32.png" },
            { RibbonCommandIds.DownloadsFolder, "ribbon-downloads-folder-32.png" },
            { RibbonCommandIds.DiscordPresence, "ribbon-discord-32.png" },
            { RibbonCommandIds.InstallModsToUsb, "ribbon-usb-32.png" },
            { RibbonCommandIds.AdvancedSettings, "ribbon-advanced-32.png" },
            { RibbonCommandIds.About, "ribbon-about-32.png" },
            { RibbonCommandIds.OpenLogFile, "ribbon-open-log-file-32.png" },
            { RibbonCommandIds.OpenLogFolder, "ribbon-open-log-folder-32.png" },
            { RibbonCommandIds.RequestMods, "ribbon-request-mods-32.png" },
            { RibbonCommandIds.SendFeedback, "ribbon-send-feedback-32.png" },
            { RibbonCommandIds.MenuConsoleProfiles, "ribbon-menu-profiles-32.png" },
            { RibbonCommandIds.MenuQuickSettings, "ribbon-menu-quick-32.png" },
            { RibbonCommandIds.MenuModdingTools, "ribbon-menu-modding-32.png" },
            { RibbonCommandIds.MenuWebManCommands, "ribbon-menu-webman-32.png" },
            { RibbonCommandIds.MenuXbdmCommands, "ribbon-menu-xbdm-32.png" },
            { RibbonCommandIds.MenuHelp, "ribbon-menu-help-32.png" },

            // Tools tab buttons (board 109). The dropdown entries (Games, Power, Mount) keep captions only.
            { RibbonCommandIds.ToolsPsGameUpdates, "ribbon-game-updates-32.png" },
            { RibbonCommandIds.ToolsPsBackupFilesManager, "ribbon-backup-files-32.png" },
            { RibbonCommandIds.ToolsPsPackageManager, "ribbon-package-manager-32.png" },
            { RibbonCommandIds.ToolsPsConsoleManager, "ribbon-console-manager-32.png" },
            { RibbonCommandIds.ToolsPsGameRegions, "ribbon-game-regions-32.png" },
            { RibbonCommandIds.ToolsPsBootPluginsEditor, "ribbon-boot-plugins-32.png" },
            { RibbonCommandIds.ToolsPsScreenshot, "ribbon-screenshot-32.png" },
            { RibbonCommandIds.ToolsPsVirtualController, "ribbon-virtual-controller-32.png" },
            { RibbonCommandIds.ToolsPsNotifyMessage, "ribbon-notify-message-32.png" },
            { RibbonCommandIds.ToolsXboxGameSaveResigner, "ribbon-game-save-32.png" },
            { RibbonCommandIds.ToolsXboxHdKey, "ribbon-hd-key-32.png" },
            { RibbonCommandIds.ToolsXboxGamesLauncher, "ribbon-games-launcher-32.png" },
            { RibbonCommandIds.ToolsXboxModuleLoader, "ribbon-module-loader-32.png" },
            { RibbonCommandIds.ToolsXboxXuidSpoofer, "ribbon-xuid-spoofer-32.png" },
            { RibbonCommandIds.ToolsXboxDashlaunchEditor, "ribbon-dashlaunch-32.png" },
            { RibbonCommandIds.ToolsXboxTakeScreenshot, "ribbon-screenshot-32.png" },
            { RibbonCommandIds.ToolsXboxNeighborhoodEditor, "ribbon-neighborhood-32.png" },
            { RibbonCommandIds.ToolsXboxNotifyMessage, "ribbon-notify-message-32.png" },
        };

        private static readonly Dictionary<string, Image> cache = new Dictionary<string, Image>();

        /// <summary>Loads the embedded ModDeck brand mark PNG (24 or 64 px). Shared and cached.</summary>
        public static Image LoadBrandMark(int size)
        {
            string file = size >= 48 ? "moddeck-mark-64.png" : "moddeck-mark-24.png";
            return LoadByFile(file);
        }

        /// <summary>Loads the dark-ink connect icon for the Signal Vermilion primary button.</summary>
        public static Image GetConnectPrimary()
        {
            return LoadByFile("ribbon-connect-dark-18.png");
        }

        private static Image LoadByFile(string file)
        {
            Image image;
            if (!cache.TryGetValue(file, out image))
            {
                image = LoadEmbedded(Namespace + file);
                cache[file] = image;
            }
            return image;
        }

        /// <summary>The command icon of a ribbon command id, shared and cached, or null when the command has no icon.</summary>
        public static Image Get(string commandId)
        {
            if (string.IsNullOrEmpty(commandId))
            {
                return null;
            }

            string file;
            if (!files.TryGetValue(commandId, out file))
            {
                return null;
            }

            return LoadByFile(file);
        }

        /// <summary>Releases the cached icons. Images from <see cref="Get"/> must not be used afterwards.</summary>
        public static void DisposeAll()
        {
            foreach (Image image in cache.Values)
            {
                if (image != null)
                {
                    image.Dispose();
                }
            }

            cache.Clear();
        }

        private static Image LoadEmbedded(string resourceName)
        {
            try
            {
                using (Stream stream = typeof(RibbonIcons).Assembly.GetManifestResourceStream(resourceName))
                {
                    if (stream == null)
                    {
                        // Visible in the build log (CI page capture reads stdout): the embedded icon is not in the assembly.
                        Console.WriteLine("RIBBON-ICON-MISSING " + resourceName);
                        return null;
                    }

                    // Copy the pixels: the source image keeps the stream, so it is disposed with the copy.
                    using (Image source = Image.FromStream(stream))
                    {
                        return new Bitmap(source);
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("RIBBON-ICON-ERROR " + resourceName + ": " + ex.Message);
                return null;
            }
        }
    }
}

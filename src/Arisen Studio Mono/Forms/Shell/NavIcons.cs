using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;

namespace ArisenStudio.Shell
{
    /// <summary>
    /// Icons for the navigation list leaves (Wave B, S4). The SVG sources sit beside the 16 px PNG files in Resources/Icons
    /// and are embedded as ArisenStudio.Icons.nav-*-16.png, the same pattern as <see cref="RibbonIcons"/>.
    /// A page key without an icon, or a resource that is not embedded, gives null and the nav list shows the caption only.
    /// </summary>
    internal static class NavIcons
    {
        private const string Namespace = "ArisenStudio.Icons.";

        private static readonly Dictionary<string, string> files = new Dictionary<string, string>
        {
            { ShellPageKeys.Dashboard, "nav-dashboard-16.png" },
            { ShellPageKeys.Downloads, "nav-downloads-16.png" },
            { ShellPageKeys.InstalledFiles, "nav-installed-files-16.png" },
            { ShellPageKeys.FileManager, "nav-file-manager-16.png" },
            { ShellPageKeys.Settings, "nav-settings-16.png" },
            { ShellPageKeys.CustomMods, "nav-custom-mods-16.png" },
            { ShellPageKeys.GameMods, "nav-game-mods-16.png" },
            { ShellPageKeys.Homebrew, "nav-homebrew-16.png" },
            { ShellPageKeys.Trainers, "nav-trainers-16.png" },
            { ShellPageKeys.Resources, "nav-resources-16.png" },
            { ShellPageKeys.PkgStore, "nav-pkg-store-16.png" },
            { ShellPageKeys.Games, "nav-games-16.png" },
            { ShellPageKeys.GameSaves, "nav-game-saves-16.png" },
            { ShellPageKeys.GameCheats, "nav-game-cheats-16.png" },
        };

        private static readonly Dictionary<string, Image> cache = new Dictionary<string, Image>();
        private static readonly Dictionary<string, Image> accentCache = new Dictionary<string, Image>();

        /// <summary>The 16 px icon of a navigation page key tinted in Signal Vermilion for active selection, shared and cached.</summary>
        public static Image LoadAccent(string pageKey)
        {
            Image baseIcon = Load(pageKey);
            if (baseIcon == null)
            {
                return null;
            }

            Image tinted;
            if (!accentCache.TryGetValue(pageKey, out tinted))
            {
                tinted = Tint(baseIcon, ArisenStudio.Controls.OldDarkSkin.Accent);
                accentCache[pageKey] = tinted;
            }

            return tinted;
        }

        private static Image Tint(Image source, Color color)
        {
            Bitmap result = new Bitmap(source.Width, source.Height);
            using (Graphics g = Graphics.FromImage(result))
            using (var attrs = new System.Drawing.Imaging.ImageAttributes())
            {
                var matrix = new System.Drawing.Imaging.ColorMatrix(new float[][]
                {
                    new float[] { 0, 0, 0, 0, 0 },
                    new float[] { 0, 0, 0, 0, 0 },
                    new float[] { 0, 0, 0, 0, 0 },
                    new float[] { 0, 0, 0, 1, 0 },
                    new float[] { color.R / 255f, color.G / 255f, color.B / 255f, 0, 1 }
                });
                attrs.SetColorMatrix(matrix);
                g.DrawImage(source, new Rectangle(0, 0, result.Width, result.Height), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attrs);
            }
            return result;
        }

        /// <summary>The 16 px icon of a navigation page key (a <see cref="ShellPageKeys"/> value), shared and cached, or null.</summary>
        public static Image Load(string pageKey)
        {
            if (string.IsNullOrEmpty(pageKey))
            {
                return null;
            }

            string file;
            if (!files.TryGetValue(pageKey, out file))
            {
                return null;
            }

            Image image;
            if (!cache.TryGetValue(file, out image))
            {
                image = LoadEmbedded(Namespace + file);
                cache[file] = image;
            }

            return image;
        }

        /// <summary>Releases the cached icons. Images from <see cref="Load"/> must not be used afterwards.</summary>
        public static void DisposeAll()
        {
            foreach (Image image in cache.Values)
            {
                if (image != null)
                {
                    image.Dispose();
                }
            }

            foreach (Image image in accentCache.Values)
            {
                if (image != null)
                {
                    image.Dispose();
                }
            }

            accentCache.Clear();
            cache.Clear();
        }

        private static Image LoadEmbedded(string resourceName)
        {
            try
            {
                using (Stream stream = typeof(NavIcons).Assembly.GetManifestResourceStream(resourceName))
                {
                    if (stream == null)
                    {
                        // Visible in the build log (the CI page capture reads stdout): the embedded icon is not in the assembly.
                        Console.WriteLine("NAV-ICON-MISSING " + resourceName);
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
                Console.WriteLine("NAV-ICON-ERROR " + resourceName + ": " + ex.Message);
                return null;
            }
        }
    }
}

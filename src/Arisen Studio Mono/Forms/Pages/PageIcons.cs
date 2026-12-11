using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using ArisenStudio.Controls;

namespace ArisenStudio.Forms.Pages
{
    /// <summary>
    /// Icons for the page toolbars. The PNG files are the old SVG icons rendered at 24 px (see the notes of Bonnard,
    /// README-Bonnard-pass5.md) and embedded as ArisenStudio.Icons.toolbar-*-24.png. Each file is loaded once and shared.
    /// A missing resource gives null, and the caller then shows the text only (the stock ActionStrip does this for a null icon).
    /// <see cref="DisposeAll"/> releases the images; the shell calls it when the application exits.
    /// </summary>
    internal static class PageIcons
    {
        // Old icon names (designer SvgImage): icons8_heart, icons8_sort, icons8_add_favorite, icons8_download_from_cloud,
        // icons8_show_details, icons8_install, icons8_uninstall, icons8_add_new, icons8_edit_details, delete (MainWindow.Designer.cs).
        public const string Favorites = "toolbar-fav-heart-24.png";
        public const string Sort = "toolbar-sort-24.png";
        public const string AddFavorite = "toolbar-add-favorite-24.png";
        public const string Download = "toolbar-download-24.png";
        public const string Details = "toolbar-details-24.png";
        public const string Install = "toolbar-install-24.png";
        public const string Uninstall = "toolbar-uninstall-24.png";
        public const string Add = "toolbar-add-new-24.png";
        public const string Edit = "toolbar-edit-details-24.png";
        public const string Delete = "toolbar-delete-24.png";
        // Downloads and Installed Files (old TileItemDownloads* and TileItemInstalledMods*, MainWindow.Designer.cs).
        public const string OpenFolder = "toolbar-opened-folder-24.png";
        public const string OpenFile = "toolbar-preview-file-24.png";
        public const string Trash = "toolbar-trash-24.png";
        // Dashboard: Latest News refresh (old icons8_refresh, MainWindow.Designer.cs).
        public const string Refresh = "toolbar-refresh-24.png";

        private const string Namespace = "ArisenStudio.Icons.";
        private static readonly Dictionary<string, Image> cache = new Dictionary<string, Image>();

        /// <summary>The shared image for an icon file name (one of the constants above), or null when it is not embedded.</summary>
        public static Image Get(string fileName)
        {
            if (string.IsNullOrEmpty(fileName))
            {
                return null;
            }
            Image image;
            if (!cache.TryGetValue(fileName, out image))
            {
                image = LoadEmbedded(Namespace + fileName);
                cache[fileName] = image;
            }
            return image;
        }

        /// <summary>
        /// Adds a compact icon + label action button to a page's action strip.
        /// </summary>
        public static ToolStripButton AddButton(ActionStrip strip, string id, string text, string iconFile, EventHandler onClick, ActionAlign align)
        {
            ToolStripButton button = strip.AddAction(id, text, Get(iconFile), onClick, align);
            button.ToolTipText = text;
            button.AccessibleName = text;
            button.DisplayStyle = button.Image != null ? ToolStripItemDisplayStyle.ImageAndText : ToolStripItemDisplayStyle.Text;
            button.TextImageRelation = TextImageRelation.ImageBeforeText;
            button.Margin = new Padding(3, 2, 3, 2);
            button.Padding = new Padding(8, 3, 10, 3);
            return button;
        }

        /// <summary>Releases every cached image and forgets it. Images from <see cref="Get"/> must not be used afterwards.</summary>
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

        internal static Image LoadEmbedded(string resourceName)
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
            {
                if (stream == null)
                {
                    return null;
                }
                using (Image source = Image.FromStream(stream))
                {
                    return new Bitmap(source);
                }
            }
        }
    }

    /// <summary>
    /// The application icon for dialogs and the shell: <c>Icon = AppIcons.Load();</c>. The embedded resource is
    /// ArisenStudio.Icons.arisenstudio.ico (the old project's arisenstudio.ico). The returned Icon is shared; do not dispose it
    /// (<see cref="Release"/> does, at exit). Null when the resource is missing: leave the form's default icon then.
    /// </summary>
    internal static class AppIcons
    {
        private const string ResourceName = "ArisenStudio.Icons.arisenstudio.ico";
        private static Icon cached;
        private static bool loaded;

        public static Icon Load()
        {
            if (!loaded)
            {
                loaded = true;
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName))
                {
                    if (stream != null)
                    {
                        cached = new Icon(stream);
                    }
                }
            }
            return cached;
        }

        /// <summary>Disposes the shared application icon. Call once at exit, after every form has closed.</summary>
        public static void Release()
        {
            if (cached != null)
            {
                cached.Dispose();
                cached = null;
            }
            loaded = false;
        }
    }
}

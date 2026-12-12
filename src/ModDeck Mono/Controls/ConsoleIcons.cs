using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;

namespace ArisenStudio.Controls
{
    /// <summary>
    /// Console pictures embedded in the assembly (csproj EmbeddedResource lines, LogicalName ArisenStudio.Icons.*).
    /// Maps a console's PlatformType to the logical name of its picture and loads that picture. A missing or unreadable
    /// picture gives null, so the caller shows its tile without a picture; nothing here throws.
    /// </summary>
    internal static class ConsoleIcons
    {
        /// <summary>Prefix of every console picture's logical resource name.</summary>
        public const string ResourcePrefix = "ArisenStudio.Icons.";

        private static readonly Dictionary<string, Image> Cache = new Dictionary<string, Image>();

        /// <summary>
        /// Pure mapping from a console type to the logical name of its picture. Matches the old setup wizard's switch
        /// (old SetupWizardDialog.cs:121-151), including PlayStation 3 Super Slim using the PlayStation 3 Slim picture
        /// (old SetupWizardDialog.cs:129-130). Any other value falls back to the PlayStation 3 Fat picture, as the old
        /// form did (old SetupWizardDialog.cs:117).
        /// </summary>
        public static string ResourceNameFor(PlatformType platformType)
        {
            switch (platformType)
            {
                case PlatformType.PlayStation3Slim:
                    return ResourcePrefix + "PlayStation3Slim.png";

                case PlatformType.PlayStation3SuperSlim:
                    return ResourcePrefix + "PlayStation3Slim.png";

                case PlatformType.PlayStation4:
                    return ResourcePrefix + "playstation4.png";

                case PlatformType.Xbox360FatWhite:
                    return ResourcePrefix + "XboxFat.png";

                case PlatformType.Xbox360EliteFatBlack:
                    return ResourcePrefix + "XboxFatElite.png";

                case PlatformType.Xbox360Slim:
                    return ResourcePrefix + "XboxSlim.png";

                case PlatformType.Xbox360SlimE:
                    return ResourcePrefix + "XboxSlimE.png";

                case PlatformType.PlayStation3Fat:
                default:
                    return ResourcePrefix + "PlayStation3Fat.png";
            }
        }

        /// <summary>
        /// The picture for a console type, or null when its picture is not embedded.
        /// </summary>
        public static Image For(PlatformType platformType)
        {
            return Load(ResourceNameFor(platformType));
        }

        /// <summary>
        /// Loads an embedded picture by its exact logical name (the name is case-sensitive). Returns null when the name is
        /// not in the assembly or the bytes cannot be decoded. Pictures are cached for the life of the process and are
        /// never disposed by callers, so a tile can be disposed without losing the shared picture.
        /// </summary>
        public static Image Load(string logicalName)
        {
            if (string.IsNullOrEmpty(logicalName))
            {
                return null;
            }

            if (Cache.TryGetValue(logicalName, out Image cached))
            {
                return cached;
            }

            Image image = null;
            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(logicalName))
                {
                    if (stream != null)
                    {
                        using (Image source = Image.FromStream(stream))
                        {
                            // Copy the pixels: GDI+ may need the source stream while the image is alive.
                            image = new Bitmap(source);
                        }
                    }
                }
            }
            catch (Exception)
            {
                // An unreadable or corrupt picture must not break the dialog; show no picture instead.
                image = null;
            }

            Cache[logicalName] = image;
            return image;
        }
    }
}

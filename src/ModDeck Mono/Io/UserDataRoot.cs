using System;
using System.IO;

namespace ArisenStudio.Io
{
    /// <summary>
    /// Chooses the per-user root folder for Arisen Studio data. The first usable value wins: the platform's
    /// ApplicationData folder, then $XDG_CONFIG_HOME, then $HOME/.config. Only rooted paths count, so a relative
    /// or empty value never makes the data land in the current directory. On Windows the ApplicationData value is
    /// always rooted, so the result there is the same as before this helper existed.
    /// </summary>
    public static class UserDataRoot
    {
        /// <summary>
        /// Pure choice of the root. Pass the platform values in; nothing is read from the environment here.
        /// When no value is usable, the ApplicationData value (possibly empty) is returned, as before.
        /// </summary>
        /// <param name="applicationDataFolder">Environment.GetFolderPath(ApplicationData).</param>
        /// <param name="xdgConfigHome">The XDG_CONFIG_HOME environment variable, or null.</param>
        /// <param name="homeFolder">The user profile folder (HOME on Linux), or null.</param>
        public static string Resolve(string applicationDataFolder, string xdgConfigHome, string homeFolder)
        {
            if (IsRooted(applicationDataFolder))
            {
                return applicationDataFolder;
            }

            if (IsRooted(xdgConfigHome))
            {
                return xdgConfigHome;
            }

            if (IsRooted(homeFolder))
            {
                return Path.Combine(homeFolder, ".config");
            }

            return applicationDataFolder ?? string.Empty;
        }

        /// <summary>
        /// The root for this machine and user, read from the environment. Never throws.
        /// </summary>
        public static string Current()
        {
            string applicationData = string.Empty;
            string home = string.Empty;

            try
            {
                applicationData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            }
            catch (Exception)
            {
                // Fall through: Resolve handles empty values.
            }

            string xdg = null;

            try
            {
                xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            }
            catch (Exception)
            {
                xdg = null;
            }

            return Resolve(applicationData, xdg, home);
        }

        private static bool IsRooted(string path)
        {
            return !string.IsNullOrWhiteSpace(path) && Path.IsPathRooted(path);
        }
    }
}

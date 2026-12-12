using System;

namespace ArisenStudio.Services.Extra
{
    /// <summary>
    /// Pure checks on a console path before a file is uploaded to it. The install templates come from remote data, so each
    /// one is checked twice: as written (no '.' or '..' segment, and no placeholder other than the three that
    /// <see cref="InstallBackupPlanner.ResolveInstallPath" /> fills), and after the fill (the filled path must pass
    /// <see cref="ConsolePathGuard" />). A template that has no placeholder gives the same string for both checks. String
    /// work only: no FTP and no file access. A refused target is not uploaded to, and the caller shows the reason.
    /// </summary>
    public static class ConsolePathGuardUpload
    {
        /// <summary>
        /// Returns the reason an upload target is refused, or null when it may be uploaded to. Never throws. The reason never
        /// includes the path itself.
        /// </summary>
        /// <param name="template"> The install path as written in the data, before its placeholders are filled. </param>
        /// <param name="consolePath"> The install path after the fill, which is where the file would be written. </param>
        /// <returns> The reason, or null. </returns>
        public static string UploadProblemWith(string template, string consolePath)
        {
            if (template == null)
            {
                return "the install path template is missing";
            }

            string[] segments = template.Split('/');

            foreach (string segment in segments)
            {
                if (segment == "..")
                {
                    return "the install path template has a '..' segment";
                }

                if (segment == ".")
                {
                    return "the install path template has a '.' segment";
                }
            }

            string unfilled = template
                .Replace(InstallBackupPlanner.RegionPlaceholder, string.Empty)
                .Replace(InstallBackupPlanner.UserIdPlaceholder, string.Empty)
                .Replace(InstallBackupPlanner.UsbDevicePlaceholder, string.Empty);

            if (unfilled.IndexOf('{') >= 0 || unfilled.IndexOf('}') >= 0)
            {
                return "the install path template has a placeholder that is not filled in";
            }

            return ConsolePathGuard.ProblemWith(consolePath, false);
        }

        /// <summary>
        /// Whether an upload target may be written to. See <see cref="UploadProblemWith" />.
        /// </summary>
        /// <param name="template"> The install path as written in the data. </param>
        /// <param name="consolePath"> The install path after the fill. </param>
        /// <returns> True when the target is accepted. </returns>
        public static bool IsSafeConsoleUploadTarget(string template, string consolePath)
        {
            return UploadProblemWith(template, consolePath) == null;
        }
    }
}

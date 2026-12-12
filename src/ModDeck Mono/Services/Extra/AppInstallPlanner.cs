using System;
using System.Collections.Generic;
using System.IO;
using ArisenStudio.Io;
using ArisenStudio.Models.Database;

namespace ArisenStudio.Services.Extra
{
    /// <summary>
    /// One file to send to the console: the local file and the console path it is uploaded to.
    /// </summary>
    public sealed class AppUploadStep
    {
        /// <summary>
        /// Create one upload step.
        /// </summary>
        /// <param name="localFile"> The file on this computer. </param>
        /// <param name="consolePath"> The absolute path on the console. </param>
        public AppUploadStep(string localFile, string consolePath)
        {
            LocalFile = localFile;
            ConsolePath = consolePath;
        }

        /// <summary>The file on this computer.</summary>
        public string LocalFile { get; private set; }

        /// <summary>The absolute path on the console the file is uploaded to.</summary>
        public string ConsolePath { get; private set; }
    }

    /// <summary>
    /// The uploads for one application install. <see cref="Refusal"/> is null when the plan is valid. A refused plan has
    /// no uploads.
    /// </summary>
    public sealed class AppInstallPlan
    {
        public AppInstallPlan()
        {
            Uploads = new List<AppUploadStep>();
        }

        /// <summary>Why nothing is planned, in plain English and safe to show. Null when the plan is valid.</summary>
        public string Refusal { get; set; }

        /// <summary>True when there is no refusal.</summary>
        public bool IsValid
        {
            get { return Refusal == null; }
        }

        /// <summary>The files to upload, in order.</summary>
        public List<AppUploadStep> Uploads { get; private set; }

        /// <summary>
        /// True for a PS4 application copied to a local USB device (old TransferDialog.cs:1869). Nothing is uploaded to a console;
        /// the copy is planned by Ps4UsbCopyRules (Services/Adapters/Ps4UsbCopy.cs).
        /// </summary>
        public bool LocalUsbCopy { get; set; }
    }

    /// <summary>
    /// The console work of one application uninstall. <see cref="Refusal"/> is null when the plan is valid.
    /// </summary>
    public sealed class AppUninstallPlan
    {
        public AppUninstallPlan()
        {
            DeletePaths = new List<string>();
            RestorePaths = new List<string>();
        }

        /// <summary>Why nothing is planned, in plain English and safe to show. Null when the plan is valid.</summary>
        public string Refusal { get; set; }

        /// <summary>True when there is no refusal.</summary>
        public bool IsValid
        {
            get { return Refusal == null; }
        }

        /// <summary>Console files to delete.</summary>
        public List<string> DeletePaths { get; private set; }

        /// <summary>Console files under dev_hdd0/game/. They are put back from the backup and never deleted.</summary>
        public List<string> RestorePaths { get; private set; }
    }

    /// <summary>
    /// Pure planning for installing and uninstalling a PS3 application: which local file goes to which console path,
    /// and which console files are deleted or restored. It does no file, network or console access; the caller does the
    /// I/O. Port of the PS3 branches of TransferDialog.InstallApplication and UninstallApplication.
    /// Names that become a local folder or file name are cleaned the same way <see cref="AppItemData"/> cleans them
    /// (<see cref="SafePath.CleanSegment"/>), and the cleaned result must still be a safe name. Names that become part of a
    /// console path are not cleaned: each must be one safe segment (<see cref="SafePath.IsSafeChildName"/>), so a
    /// separator, a dot-only name such as '..', a blank name or a placeholder is refused.
    /// </summary>
    public static class AppInstallPlanner
    {
        /// <summary>The console folder whose files are put back from a backup rather than deleted.</summary>
        public const string GameFolderMarker = "dev_hdd0/game/";

        /// <summary>
        /// Plan the upload of one application file to the console.
        /// </summary>
        /// <param name="app"> The application. </param>
        /// <param name="file"> The download file the user picked (the old code always used the first one). </param>
        /// <param name="localFile"> The downloaded file on this computer (the caller uses <see cref="AppItemData.LocalFilePath"/>). </param>
        /// <param name="platform"> The connected console's platform. Only PS3 is planned. </param>
        /// <param name="installToLocalUsb"> The old "install game mods to a USB device" setting. Not planned: it needs the local USB picker. </param>
        /// <returns> The plan. Refused plans have no uploads. </returns>
        public static AppInstallPlan PlanInstall(AppItemData app, AppItemFile file, string localFile, Platform platform, bool installToLocalUsb)
        {
            AppInstallPlan plan = new AppInstallPlan();

            // PS4 applications: the local USB copy is the PS4 install (old TransferDialog.cs:1869). It is allowed now.
            if (platform == Platform.PS4 && installToLocalUsb)
            {
                if (app == null || file == null)
                {
                    plan.Refusal = "There is no application or download file to install.";
                    return plan;
                }

                plan.LocalUsbCopy = true;
                return plan;
            }

            if (platform != Platform.PS3)
            {
                plan.Refusal = "Installing an application is planned for PS3 consoles only.";
                return plan;
            }

            if (installToLocalUsb)
            {
                plan.Refusal = "Installing an application to a local USB device is not available in this build (it needs the local USB picker).";
                return plan;
            }

            if (app == null || file == null)
            {
                plan.Refusal = "There is no application or download file to install.";
                return plan;
            }

            string problem = LocalNamesProblem(app, file);
            if (problem != null)
            {
                plan.Refusal = problem;
                return plan;
            }

            if (string.IsNullOrWhiteSpace(localFile))
            {
                plan.Refusal = "The downloaded file has no local path.";
                return plan;
            }

            string consolePath;
            problem = ConsolePathProblem(app, file, out consolePath);
            if (problem != null)
            {
                plan.Refusal = problem;
                return plan;
            }

            if (string.IsNullOrEmpty(Path.GetFileName(consolePath)))
            {
                plan.Refusal = "The install path does not end in a file name.";
                return plan;
            }

            plan.Uploads.Add(new AppUploadStep(localFile, consolePath));
            return plan;
        }

        /// <summary>
        /// Plan the console side of an uninstall of one application file.
        /// </summary>
        /// <param name="app"> The application. </param>
        /// <param name="file"> The download file (the old code uses the first one when no install record exists). </param>
        /// <param name="platform"> The connected console's platform. Only PS3 is planned. </param>
        /// <returns> The plan. A path with no file name plans nothing, as the old code did. </returns>
        public static AppUninstallPlan PlanUninstall(AppItemData app, AppItemFile file, Platform platform)
        {
            AppUninstallPlan plan = new AppUninstallPlan();

            if (platform != Platform.PS3)
            {
                plan.Refusal = "Uninstalling an application is planned for PS3 consoles only.";
                return plan;
            }

            if (app == null || file == null)
            {
                plan.Refusal = "There is no application or download file to uninstall.";
                return plan;
            }

            string consolePath;
            string problem = ConsolePathProblem(app, file, out consolePath);
            if (problem != null)
            {
                plan.Refusal = problem;
                return plan;
            }

            if (!Path.HasExtension(consolePath))
            {
                return plan;
            }

            if (consolePath.IndexOf(GameFolderMarker, StringComparison.Ordinal) >= 0)
            {
                plan.RestorePaths.Add(consolePath);
            }
            else
            {
                plan.DeletePaths.Add(consolePath);
            }

            return plan;
        }

        // Returns why the local folder or file name would be unsafe, or null. Only the names that build the local path are checked.
        private static string LocalNamesProblem(AppItemData app, AppItemFile file)
        {
            if (!LocalNameOk(app.Name))
            {
                return "The application has no usable name.";
            }

            if (!string.IsNullOrWhiteSpace(app.CreatedBy) && !LocalNameOk(app.CreatedBy))
            {
                return "The application's author name cannot be used as a folder name.";
            }

            if (!LocalNameOk(file.Name))
            {
                return "The download file has no usable name.";
            }

            if (!string.IsNullOrWhiteSpace(file.Version) && !LocalNameOk(file.Version))
            {
                return "The download file's version cannot be used in a file name.";
            }

            return null;
        }

        // A name that is one folder or file name on this computer, after the same cleaning AppItemData.LocalFilePath uses.
        private static bool LocalNameOk(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return false;
            }

            return SafePath.IsSafeChildName(SafePath.CleanSegment(name));
        }

        // Fills the install path of the file from the app and the file, and checks every filled-in value and every
        // folder and file name. Returns the refusal, or null with the console path in consolePath.
        private static string ConsolePathProblem(AppItemData app, AppItemFile file, out string consolePath)
        {
            consolePath = null;

            string path = file.InstallPath;
            if (string.IsNullOrWhiteSpace(path))
            {
                return "The download file has no install path on the console.";
            }

            if (path.Contains("{title_id}"))
            {
                if (!IsConsoleName(app.TitleId))
                {
                    return "The title id is blank or is not a safe name.";
                }

                path = path.Replace("{title_id}", app.TitleId);
            }

            if (path.Contains("{name}"))
            {
                if (!IsConsoleName(file.Name))
                {
                    return "The download file's name is blank or is not a safe name.";
                }

                path = path.Replace("{name}", file.Name);
            }

            if (path.Contains("{version}"))
            {
                if (!IsConsoleName(file.Version))
                {
                    return "The download file's version is blank or is not a safe name.";
                }

                path = path.Replace("{version}", file.Version);
            }

            if (path.IndexOf('{') >= 0 || path.IndexOf('}') >= 0)
            {
                return "The install path has a placeholder that is not known.";
            }

            if (!path.StartsWith("/", StringComparison.Ordinal))
            {
                return "The install path is not an absolute path on the console.";
            }

            foreach (string part in path.Split('/'))
            {
                if (part.Length == 0)
                {
                    continue;
                }

                if (!SafePath.IsSafeChildName(part))
                {
                    return "The install path has a folder or file name that is not safe.";
                }
            }

            consolePath = path;
            return null;
        }

        // One value that goes into a console path: a single safe segment with no braces. Never cleaned.
        private static bool IsConsoleName(string value)
        {
            return SafePath.IsSafeChildName(value) && value.IndexOfAny(new char[] { '{', '}' }) < 0;
        }
    }
}

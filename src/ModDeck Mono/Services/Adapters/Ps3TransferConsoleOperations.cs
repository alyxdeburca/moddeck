using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using ArisenStudio.Extensions;
using ArisenStudio.Forms.Dialogs;
using ArisenStudio.Io;
using ArisenStudio.Models.Database;
using ArisenStudio.Models.Resources;
using ArisenStudio.Services.Extra;
using ArisenStudio.Services.Transfers;
using FluentFTP;

namespace ArisenStudio.Services.Adapters
{
    /// <summary>
    /// <see cref="ITransferConsoleOperations"/> for a PS3 over FTP: install and uninstall of custom mods, mods,
    /// packages and game saves. Port of the PS3 branches of the old TransferDialog, using <see cref="FtpService"/>,
    /// WebManExtensions, <see cref="InstallBackupPlanner"/>, <see cref="ConsolePaths"/>, <see cref="GameRegionPlanner"/>
    /// and the helpers in <c>Services.Transfers</c>. Nothing here opens a connection: the FTP client is the host's.
    ///
    /// NOT AVAILABLE, reported with one status line and no console access:
    ///  - Xbox 360 profiles (needs XDevkit, the M7 decision), PS4 profiles, and PS4 applications / Xbox trainers.
    ///  - The "install to a local USB device" settings (they copy to a computer drive and need the local USB picker, not ported).
    ///  - No console profile connected.
    ///
    /// Differences from the old dialog, all deliberate:
    ///  - Uploads, deletes and backups are awaited (the old code dropped several Tasks, so errors were lost and an
    ///    uninstall could finish before its files were restored).
    ///  - An install that matched no local file fails instead of "succeeding" with 0 files and recording an install.
    ///  - The game folder region check cancels when NO folder is found (see <see cref="Ps3TransferHooks.LegacyInvertedRegionFolderCheck"/>).
    ///  - Folder deletes use the resolved path and refuse a path with an unresolved placeholder or a bare mount point.
    ///  - A game file is backed up from the console only if it exists there; a missing original is reported, not an error.
    ///  - Installed-mod and package records are edited with null-safe code (the old SettingsData helpers throw on null fields).
    /// </summary>
    public sealed class Ps3TransferConsoleOperations : ITransferConsoleOperations
    {
        // The en_US value of CANT_FIND_BACKUP_FILE (en_US.resx:193-200). Used as the fallback when the key is missing.
        private const string CantFindBackupFallback =
            "There is a backup data for {0}.\n\nHowever, this file has either been moved or deleted.\n\n"
            + "If you've moved this file, go to Tools > Game Backup Files and set the new local file path. If this file was deleted, remove the backup file data and backup the file again.\n\n"
            + "This file cannot be uninstalled to avoid missing game files, so it will be ignored.";

        private const string XboxMessage =
            "Installing to an Xbox 360 is not available in this build. It needs the Xbox development kit library (XDevkit), which is not part of this port yet.";

        private const string Ps4Message =
            "Installing to a PS4 is not part of the PS3 transfer adapter, so nothing was changed on the console.";

        private readonly AdapterContext _context;
        private readonly FtpService _ftp;
        private readonly Ps3TransferHooks _hooks;

        public Ps3TransferConsoleOperations(AdapterContext context, FtpService ftp, Ps3TransferHooks hooks)
        {
            if (context == null)
            {
                throw new ArgumentNullException("context");
            }

            if (ftp == null)
            {
                throw new ArgumentNullException("ftp");
            }

            _context = context;
            _ftp = ftp;
            _hooks = hooks ?? new Ps3TransferHooks();
        }

        // ------------------------------------------------------------------------------------------------------
        // Session
        // ------------------------------------------------------------------------------------------------------

        private sealed class Session
        {
            public TransferRequest Request;
            public ITransferHost Host;
            public SettingsData Settings;
            public ConsoleProfile Profile;
        }

        private sealed class Resolved
        {
            public string Region = string.Empty;
            public string UserId = string.Empty;
            public string Usb = string.Empty;
        }

        private sealed class BackupOwner
        {
            public Platform Platform;

            /// <summary>The category id stored on the backup record.</summary>
            public string CategoryId;

            /// <summary>The folder name under the backup root (the category id for mods, the custom item id for custom mods).</summary>
            public string FolderId;
        }

        private sealed class UninstallPlan
        {
            public string CategoryId;
            public string CategoryTitle;
            public int ModId;
            public bool IsCustom;
            public string Name;
            public List<string> Templates = new List<string>();
            public DownloadFiles Files;
            public BackupOwner Backup;
        }

        private bool Begin(TransferRequest request, ITransferHost host, out Session session)
        {
            session = null;
            host.Progress.Report(0);
            host.IsSuccessful = false;

            ConsoleProfile profile = request.ConsoleProfile ?? _context.Profile;

            if (profile == null)
            {
                host.UpdateStatus(Text(host, "NO_CONSOLE_PROFILE", "No console is connected. Connect to a console first; nothing was changed."));
                return false;
            }

            if (profile.Platform == Platform.XBOX360)
            {
                host.UpdateStatus(XboxMessage);
                return false;
            }

            if (profile.Platform != Platform.PS3)
            {
                host.UpdateStatus(Ps4Message);
                return false;
            }

            session = new Session
            {
                Request = request,
                Host = host,
                Settings = request.Settings ?? _context.Settings,
                Profile = profile
            };

            return true;
        }

        private static Task Done()
        {
            return Task.FromResult(0);
        }

        // ------------------------------------------------------------------------------------------------------
        // ITransferConsoleOperations
        // ------------------------------------------------------------------------------------------------------

        public async Task InstallMods(TransferRequest request, ITransferHost host)
        {
            Session s;

            if (!Begin(request, host, out s))
            {
                return;
            }

            try
            {
                await InstallModsCore(s);
            }
            catch (OperationCanceledException)
            {
                Canceled(s, "INSTALL_CANCELED", "Install canceled.");
            }
            catch (Exception ex)
            {
                Failed(s, ex, "FILES_INSTALL_ERROR", "Unable to install files. Error: {0}");
            }
        }

        public async Task UninstallMods(TransferRequest request, ITransferHost host)
        {
            Session s;

            if (!Begin(request, host, out s))
            {
                return;
            }

            try
            {
                await UninstallModsCore(s);
            }
            catch (OperationCanceledException)
            {
                Canceled(s, "UNINSTALL_CANCELED", "Uninstall canceled.");
            }
            catch (Exception ex)
            {
                Failed(s, ex, "FILES_UNINSTALL_ERROR", "Unable to uninstall files. Error: {0}");
            }
        }

        public async Task InstallCustom(TransferRequest request, ITransferHost host)
        {
            Session s;

            if (!Begin(request, host, out s))
            {
                return;
            }

            try
            {
                await InstallCustomCore(s);
            }
            catch (OperationCanceledException)
            {
                Canceled(s, "INSTALL_CANCELED", "Install canceled.");
            }
            catch (Exception ex)
            {
                Failed(s, ex, "FILES_INSTALL_ERROR", "Unable to install files. Error: {0}");
            }
        }

        public async Task UninstallCustom(TransferRequest request, ITransferHost host)
        {
            Session s;

            if (!Begin(request, host, out s))
            {
                return;
            }

            try
            {
                await UninstallCustomCore(s);
            }
            catch (OperationCanceledException)
            {
                Canceled(s, "UNINSTALL_CANCELED", "Uninstall canceled.");
            }
            catch (Exception ex)
            {
                Failed(s, ex, "FILES_UNINSTALL_ERROR", "Unable to uninstall files. Error: {0}");
            }
        }

        public async Task InstallPackage(TransferRequest request, ITransferHost host)
        {
            Session s;

            if (!Begin(request, host, out s))
            {
                return;
            }

            try
            {
                await InstallPackageCore(s);
            }
            catch (OperationCanceledException)
            {
                Canceled(s, "INSTALL_CANCELED", "Install canceled.");
            }
            catch (Exception ex)
            {
                Failed(s, ex, "FILES_INSTALL_ERROR", "Unable to install files. Error: {0}");
            }
        }

        public async Task UninstallPackage(TransferRequest request, ITransferHost host)
        {
            Session s;

            if (!Begin(request, host, out s))
            {
                return;
            }

            try
            {
                await UninstallPackageCore(s);
            }
            catch (OperationCanceledException)
            {
                Canceled(s, "UNINSTALL_CANCELED", "Uninstall canceled.");
            }
            catch (Exception ex)
            {
                Failed(s, ex, "FILE_UNINSTALL_ERROR", "Unable to uninstall file. Error: {0}");
            }
        }

        public async Task InstallGameSave(TransferRequest request, ITransferHost host)
        {
            Session s;

            if (!Begin(request, host, out s))
            {
                return;
            }

            try
            {
                await InstallGameSaveCore(s);
            }
            catch (OperationCanceledException)
            {
                Canceled(s, "INSTALL_CANCELED", "Install canceled.");
            }
            catch (Exception ex)
            {
                Failed(s, ex, "FILES_INSTALL_ERROR", "Unable to install files. Error: {0}");
            }
        }

        // PS3 applications. A PS4 or Xbox 360 profile is refused by Begin, with its own message.
        // A PS4 application is copied to a local USB device when the "install to USB" setting is on (see InstallPs4ApplicationToUsbAsync).
        public async Task InstallApplication(TransferRequest request, ITransferHost host)
        {
            if (request != null && Ps4UsbCopyRules.IsPs4Application(request.AppItem))
            {
                await InstallPs4ApplicationToUsbAsync(request, host);
                return;
            }

            Session s;

            if (!Begin(request, host, out s))
            {
                return;
            }

            try
            {
                await InstallApplicationCore(s);
            }
            catch (OperationCanceledException)
            {
                Canceled(s, "INSTALL_CANCELED", "Install canceled.");
            }
            catch (Exception ex)
            {
                Failed(s, ex, "FILES_INSTALL_ERROR", "Unable to install files. Error: {0}");
            }
        }

        public async Task UninstallApplication(TransferRequest request, ITransferHost host)
        {
            Session s;

            if (!Begin(request, host, out s))
            {
                return;
            }

            try
            {
                await UninstallApplicationCore(s);
            }
            catch (OperationCanceledException)
            {
                Canceled(s, "UNINSTALL_CANCELED", "Uninstall canceled.");
            }
            catch (Exception ex)
            {
                Failed(s, ex, "FILES_UNINSTALL_ERROR", "Unable to uninstall files. Error: {0}");
            }
        }

        // Trainers are an Xbox 360 page only (old MainWindow.cs:1494, PageTrainersXbox). The console install needs XDevkit, which
        // is not ported, so it stays refused. The local USB copy is a file copy only (old TransferDialog.cs:2635-2716), so it is
        // done here when the "install mods to USB" setting is on. Nothing is sent to the console and nothing is deleted.
        public async Task InstallTrainer(TransferRequest request, ITransferHost host)
        {
            if (request == null || request.Settings == null || !request.Settings.InstallGameModsToUsbDevice)
            {
                host.Progress.Report(0);
                host.IsSuccessful = false;
                host.UpdateStatus("Installing Xbox 360 trainers is not available in this build. It needs the Xbox development kit library (XDevkit), which is not part of this port yet.");
                return;
            }

            try
            {
                await InstallTrainerToLocalUsbAsync(request, host);
            }
            catch (Exception ex)
            {
                host.Progress.Report(0);
                host.IsSuccessful = false;
                host.UpdateStatus(Format(host, "FILES_INSTALL_ERROR", "Unable to install files. Error: {0}", ex.Message), ex);
            }
        }

        /// <summary>
        /// Trainer to a local USB device (old TransferDialog.cs:2635-2716). The archive is downloaded first, as the old code did,
        /// then the device is chosen and the install files are copied to <c>&lt;device&gt;Mods\&lt;TitleId&gt;\&lt;trainer&gt;\</c>,
        /// matched by name, overwriting as the mod copy does (parity). The old cleanup that deleted the download is NOT ported
        /// (no deletes). Unsafe folder names are refused. UNVERIFIED (needs a device and a desktop).
        /// </summary>
        private async Task InstallTrainerToLocalUsbAsync(TransferRequest request, ITransferHost host)
        {
            if (TransferDownloadOperations.NetworkDisabled)
            {
                host.Progress.Report(0);
                host.UpdateStatus(Text(host, "SMOKE_NO_DOWNLOAD", "Downloads are off in smoke mode (no network)."));
                return;
            }

            // Types come from the request, so no trainer type name is needed here (its namespace is not in this file's usings).
            var game = request.TrainerGame;
            var trainer = request.TrainerItem;

            if (game == null || trainer == null)
            {
                throw new InvalidOperationException("No trainer was given to install.");
            }

            string titleFolder = ArisenStudio.Forms.Tools.ToolFormSupport.RemoveInvalidFileNameChars(game.TitleId);
            string trainerFolder = ArisenStudio.Forms.Tools.ToolFormSupport.RemoveInvalidFileNameChars(trainer.Name);

            if (!SafePath.IsSafeChildName(titleFolder) || !SafePath.IsSafeChildName(trainerFolder))
            {
                host.Progress.Report(0);
                host.IsSuccessful = false;
                host.UpdateStatus("The trainer's title ID or name is not a safe folder name. Install canceled.");
                return;
            }

            host.UpdateStatus(Text(host, "ARCHIVE_DOWNLOADING_EXTRACTING_ARCHIVE", "Downloading and extracting archive..."));
            await game.DownloadArchiveFiles(trainer, host.Progress);

            string dataDirectory = ExistingLocalDirectory(game.DownloadDataDirectory(trainer));

            IList<ListItem> devices = RemovableMountsIo.GetUsbDevices();

            if (devices == null || devices.Count == 0)
            {
                host.Progress.Report(0);
                host.IsSuccessful = false;
                host.UpdateStatus("No USB devices found. Insert a USB device and try again. Install canceled.");
                return;
            }

            string root = _hooks.ChooseLocalUsbRoot == null ? null : await _hooks.ChooseLocalUsbRoot(devices, host);

            if (string.IsNullOrEmpty(root))
            {
                host.Progress.Report(0);
                host.IsSuccessful = false;
                host.UpdateStatus("No USB device selected. Install canceled.");
                return;
            }

            if (!Directory.Exists(dataDirectory))
            {
                host.Progress.Report(0);
                host.IsSuccessful = false;
                host.UpdateStatus("The downloaded files were not found. Install canceled.");
                return;
            }

            string destination = TransferLocalPaths.UsbInstallFolder(root, "Mods", titleFolder, trainerFolder);
            _ = Directory.CreateDirectory(destination);

            int copied = 0;
            string[] localFiles = Directory.GetFiles(dataDirectory, "*.*", SearchOption.AllDirectories);
            string[] installPaths = trainer.InstallPaths ?? new string[0];

            foreach (string installFile in installPaths)
            {
                foreach (string localFile in localFiles)
                {
                    string localName = Path.GetFileName(localFile);

                    if (installFile.EndsWith(localName, StringComparison.Ordinal))
                    {
                        File.Copy(localFile, Path.Combine(destination, localName), true);
                        copied++;
                    }
                }
            }

            host.Progress.Report(100);
            host.LocalPath = destination;

            if (copied == 0)
            {
                host.IsSuccessful = false;
                host.UpdateStatus("No trainer files matched the install paths. Nothing was copied to " + destination);
                return;
            }

            host.IsSuccessful = true;
            host.UpdateStatus("Installed " + copied + " file(s) to " + destination);
        }

        // ------------------------------------------------------------------------------------------------------
        // Mods
        // ------------------------------------------------------------------------------------------------------

        private async Task InstallModsCore(Session s)
        {
            ITransferHost host = s.Host;
            ModItemData mod = s.Request.ModItem;

            if (mod == null)
            {
                throw new InvalidOperationException("No mod was given to install.");
            }

            CategoryItem category = s.Request.Category ?? _context.Catalog.FindCategory(mod.CategoryId);

            if (category == null)
            {
                throw new InvalidOperationException("The category of this mod is not in the loaded database (" + mod.CategoryId + ").");
            }

            host.SetHeader(category.Title, mod.Name);
            host.UpdateStatus(TransferStatusText.PreparingLine(Text(host, "PREPARING_INSTALL", "Preparing to install files..."), mod.Name, mod.CategoryId));

            DownloadFiles files = PickFiles(s.Request, mod.DownloadFiles);

            if (files == null)
            {
                Canceled(s, "NO_DOWNLOAD_FILES_SELECTED", "No archive file download selected.", "INSTALL_CANCELED", "Install canceled.");
                return;
            }

            RequireInstallPaths(files);

            // D-109: the install paths are checked for their root before anything is downloaded.
            string rootProblem = FirstRootProblem(files.InstallPaths);
            if (rootProblem != null)
            {
                host.Progress.Report(0);
                host.IsSuccessful = false;
                host.UpdateStatus(RootRefused(host, rootProblem));
                return;
            }

            host.UpdateStatus(Text(host, "DOWNLOADING_EXTRACTING_ARCHIVE", "Downloading and extracting archive..."));

            Func<ModItemData, DownloadFiles, CategoryItem, IProgress<int>, Task> download = _hooks.ModArchiveDownloader;

            if (download != null)
            {
                await download(mod, files, category, host.Progress);
            }
            else
            {
                await mod.DownloadArchiveFiles(files, category, host.Progress);
            }

            string dataDirectory = ExistingLocalDirectory(mod.DownloadDataDirectory(files, category));

            // Install to a local USB device (MW1-039, GRANT 5): the old flow copies the install files after the download
            // and never talks to the console (TransferDialog.cs:715-768). No console checks or FTP upload follow.
            if (s.Settings.InstallGameModsToUsbDevice)
            {
                await InstallModToLocalUsbAsync(host, mod, category, files, dataDirectory);
                return;
            }

            // Installed already: ask before overwriting.
            if (FindInstalled(s.Profile, mod.CategoryId, mod.Id, false) != null)
            {
                string question = Format(host, "REINSTALL_FILES", "{0} is already installed ({1}). Install it again and overwrite its files?", TransferStatusText.NameWithVersion(mod.Name, mod.Version), category.Title);

                if (host.Ask(question, Text(host, "OVERWRITE_MODS", "Overwrite Mods"), MessageBoxButtons.YesNo, MessageBoxIcon.Exclamation) == DialogResult.No)
                {
                    Canceled(s, "INSTALL_CANCELED", "Install canceled.");
                    return;
                }
            }

            // Another mod of the same game is installed: offer to remove it first.
            InstalledModInfo other = FindOtherInCategory(s.Profile, mod.CategoryId, mod.Id, false);

            if (other != null)
            {
                string otherName = NameOfRecord(s, other);
                string question = Format(host, "ANOTHER_MOD_INSTALLED", "{0} is installed to: {1}\n\nInstalling multiple mods for the same game can lead to problems such as conflicts.\n\nDo you want to uninstall the current files?", otherName, category.Title);

                if (host.Ask(question, Text(host, "OVERWRITE_MODS", "Overwrite Mods"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                {
                    int removed = await UninstallRecordAsync(s, other);

                    if (removed < 0)
                    {
                        return;
                    }

                    host.SetHeader(category.Title, mod.Name);
                }
            }

            if (files.InstallsToRebugFolder)
            {
                string notice = Text(host, "NOTICE_INSTALL_REBUG_FILES", "These files are being installed to the firmware folder (dev_rebug) which is for REBUG Custom Firmware only. Please read everything below before proceeding.\n\n- It's recommended to first create a backup of the entire folder before installing any files.\n- Your console must be running Rebug custom firmware.\n- REBUG TOOLBOX must be open during installation\n- Any missing or corrupt files in this folder can impact your console performance.\n- If you have issues after rebooting console, enter recovery mode and reinstall the custom firmware.\n\nOnly continue at your own risk and only if you know what you're doing.\n\nDo you want to continue?");

                if (host.Ask(notice, Text(host, "IMPORTANT_MESSAGE", "Important Message"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.No)
                {
                    Canceled(s, "INSTALL_CANCELED", "Install canceled.");
                    return;
                }
            }

            Resolved resolved = new Resolved();

            if (files.RequiresGameRegion)
            {
                host.UpdateStatus(Text(host, "GETTING_GAME_REGION", "Getting game region..."));

                string region = await FindRegionAsync(s, category, mod.CategoryId);

                IList<ListItem> gameFolders = await _ftp.GetFolderNamesAsync(GameRegionPlanner.RegionFolderRoot);
                List<string> gameFolderNames = new List<string>();

                foreach (ListItem folder in gameFolders)
                {
                    gameFolderNames.Add(folder.Name);
                }

                GameRegionDecision decision = GameRegionPlanner.CheckInstallRegion(
                    true, region, mod.IsAnyRegion, category.Regions, gameFolderNames, s.Settings.RememberGameRegions, _hooks.LegacyInvertedRegionFolderCheck);

                if (!decision.CanInstall)
                {
                    RegionRefused(s, decision.Failure);
                    return;
                }

                resolved.Region = decision.Region;

                if (decision.RememberRegion)
                {
                    GameRegionPlanner.Upsert(s.Settings.GameRegionsPs3, mod.CategoryId, decision.Region);
                    _context.Save();
                }

                host.UpdateStatus(Format(host, "FOUND_GAME_REGION", "Found game region: {0}", resolved.Region));
            }

            if (files.RequiresUserId)
            {
                resolved.UserId = await FindUserIdAsync(s);

                if (string.IsNullOrEmpty(resolved.UserId))
                {
                    Canceled(s, "NO_USER_PROFILE_SELECTED", "No user profile selected.", "INSTALL_CANCELED", "Install canceled.");
                    return;
                }

                host.UpdateStatus(Format(host, "FOUND_USER_PROFILE", "Found user profile: {0}", resolved.UserId));
            }

            if (files.RequiresUsbDevice)
            {
                string ask = Text(host, "INSERT_USB_DEVICE_TO_CONSOLE", "One or more files needs to be installed to a USB device which is connected to your console.\n\nInsert a USB device to your console and click 'Yes' to continue. Otherwise click 'No' to ignore these files.");

                if (host.Ask(ask, Text(host, "INSTALL_FILES_TO_USB_DEVICE", "Install Files to USB"), MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                {
                    host.UpdateStatus(Text(host, "GETTING_USB_DEVICE", "Getting USB device..."));
                    resolved.Usb = await _ftp.GetUsbPathAsync();

                    if (string.IsNullOrEmpty(resolved.Usb))
                    {
                        Canceled(s, "NO_USB_DEVICES_CONNECTED", "No USB devices connected.", "INSTALL_CANCELED", "Install canceled.");
                        return;
                    }

                    host.UpdateStatus(Format(host, "FOUND_USB_DEVICE", "Found USB device: {0}", resolved.Usb));
                }
            }

            host.UpdateStatus(Text(host, "STARTING_INSTALL", "Starting install..."));

            BackupOwner owner = new BackupOwner { Platform = mod.GetPlatform(), CategoryId = mod.CategoryId, FolderId = mod.CategoryId };
            int count = await UploadFilesAsync(s, files.InstallPaths, dataDirectory, resolved, owner);

            if (count == 0)
            {
                throw new InvalidOperationException("None of the downloaded files matched the install paths of this mod, so nothing was installed.");
            }

            host.Progress.Report(90);

            if (s.Settings.CleanUpLocalFilesAfterInstalling)
            {
                host.UpdateStatus(Text(host, "CLEANING_INSTALL_FILES", "Cleaning the local installation files..."));
                CleanUp(s.Settings.PathDownloads.GetFullPath(s.Settings.PathAppData), dataDirectory, mod.ArchiveZipFile(files, category));
                host.Progress.Report(95);
            }

            UpdateInstalled(s.Settings, s.Profile, category.Id, category.CategoryType, mod.Id, mod.Name, count, files, false);
            _context.Save();

            host.Progress.Report(100);
            host.IsSuccessful = true;

            await PopupAsync(s, TransferStatusText.InstalledPopup(category.Title, files.Name, count));

            string done = Format(host, "FILES_INSTALL_SUCCESS", "Successfully installed {0} files.", count);

            if (category.CategoryType == CategoryType.Game)
            {
                done = TransferStatusText.WithSuffix(done, Text(host, "READY_TO_START_GAME", "Ready to start game."));
            }

            host.UpdateStatus(done);
        }

        private async Task UninstallModsCore(Session s)
        {
            ITransferHost host = s.Host;
            ModItemData mod = s.Request.ModItem;

            if (mod == null)
            {
                throw new InvalidOperationException("No mod was given to uninstall.");
            }

            CategoryItem category = s.Request.Category ?? _context.Catalog.FindCategory(mod.CategoryId);

            if (category == null)
            {
                throw new InvalidOperationException("The category of this mod is not in the loaded database (" + mod.CategoryId + ").");
            }

            host.SetHeader(category.Title, mod.Name);
            host.UpdateStatus(Text(host, "PREPARING_UNINSTALL", "Preparing to uninstall files..."));
            host.UpdateStatus(Text(host, "GETTING_PREVIOUS_INSTALL", "Getting previous install details..."));

            InstalledModInfo installed = FindInstalled(s.Profile, mod.CategoryId, mod.Id, false);
            DownloadFiles files;

            if (installed != null && installed.DownloadFiles != null)
            {
                files = installed.DownloadFiles;
                host.UpdateStatus(Text(host, "FOUND_PREVIOUS_INSTALL", "Found previous installation details."));
            }
            else
            {
                host.UpdateStatus(Text(host, "NO_PREVIOUS_INSTALL_FOUND", "No previous installation found.") + " " + Text(host, "GETTING_DOWNLOAD_FILES", "Getting archive file download link..."));
                files = PickFiles(s.Request, mod.DownloadFiles);
            }

            if (files == null)
            {
                Canceled(s, "NO_DOWNLOAD_FILES_SELECTED", "No archive file download selected.", "UNINSTALL_CANCELED", "Uninstall canceled.");
                return;
            }

            RequireInstallPaths(files);

            UninstallPlan plan = new UninstallPlan
            {
                CategoryId = mod.CategoryId,
                CategoryTitle = category.Title,
                ModId = mod.Id,
                IsCustom = false,
                Name = files.Name,
                Files = files,
                Backup = new BackupOwner { Platform = mod.GetPlatform(), CategoryId = mod.CategoryId, FolderId = mod.CategoryId }
            };
            plan.Templates.AddRange(files.InstallPaths);

            int removed = await RunUninstallPlanAsync(s, plan, category, s.Request.GameRegion);

            if (removed >= 0)
            {
                host.Progress.Report(100);
                host.IsSuccessful = true;
                host.UpdateStatus(Format(host, "FILES_UNINSTALL_SUCCESS", "Successfully uninstalled {0} files.", removed));
            }
        }

        // ------------------------------------------------------------------------------------------------------
        // Custom mods
        // ------------------------------------------------------------------------------------------------------

        private async Task InstallCustomCore(Session s)
        {
            ITransferHost host = s.Host;
            CustomItemData custom = s.Request.CustomMod;

            if (custom == null)
            {
                throw new InvalidOperationException("No custom mod was given to install.");
            }

            CategoryItem category = s.Request.Category ?? _context.Catalog.FindCategory(custom.Category);
            string categoryTitle = category != null ? category.Title : custom.Category;
            CategoryType categoryType = category != null ? category.CategoryType : custom.CategoryType;

            host.SetHeader(categoryTitle, custom.Name);
            host.UpdateStatus(Text(host, "PREPARING_INSTALL", "Preparing to install files..."));

            List<ListItem> files = custom.Files ?? new List<ListItem>();

            if (files.Count == 0)
            {
                throw new InvalidOperationException("This custom mod has no files.");
            }

            host.UpdateStatus(Text(host, "CHECKING_FILES", "Checking Files"));

            foreach (ListItem file in files)
            {
                // Name is the local file, Value is the console path (as NewCustomDialog stores them).
                if (string.IsNullOrEmpty(file.Name) || !File.Exists(file.Name))
                {
                    host.Progress.Report(0);
                    string missing = Format(host, "FILES_INSTALL_ERROR", "Unable to install files. Error: {0}", Text(host, "FILE_UPLOAD_NOT_FOUND", "This file doesn't exist on your computer. " + file.Name));
                    host.Ask(missing, Text(host, "ERROR", "Error"), MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                    host.UpdateStatus(Text(host, "INSTALL_CANCELED", "Installation canceled."));
                    return;
                }

                if (string.IsNullOrEmpty(file.Value))
                {
                    throw new InvalidOperationException("A file of this custom mod has no console path: " + file.Name);
                }
            }

            // D-106: every console target goes through ConsolePathGuard (D-102, D-103) and ConsolePathGuardUpload (D-105)
            // before the first upload, so a refused target uploads nothing. The status line names it and the transfer stops.
            foreach (ListItem file in files)
            {
                if (!CanUploadTo(host, file.Value, file.Value))
                {
                    host.Progress.Report(0);
                    host.IsSuccessful = false;
                    return;
                }
            }

            if (FindInstalled(s.Profile, custom.Category, custom.Id, true) != null)
            {
                string question = Format(host, "REINSTALL_FILES", "{0} is already installed ({1}). Install it again and overwrite its files?", TransferStatusText.NameWithVersion(custom.Name, custom.Version), categoryTitle);

                if (host.Ask(question, Text(host, "OVERWRITE_MODS", "Overwrite Mods"), MessageBoxButtons.YesNo, MessageBoxIcon.Exclamation) == DialogResult.No)
                {
                    Canceled(s, "INSTALL_CANCELED", "Install canceled.");
                    return;
                }
            }

            InstalledModInfo other = FindOtherInCategory(s.Profile, custom.Category, custom.Id, true);

            if (other != null)
            {
                string question = Format(host, "ANOTHER_MOD_INSTALLED", "{0} is installed to: {1}\n\nInstalling multiple mods for the same game can lead to problems such as conflicts.\n\nDo you want to uninstall the current files?", NameOfRecord(s, other), categoryTitle);

                if (host.Ask(question, Text(host, "OVERWRITE_MODS", "Overwrite Mods"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                {
                    if (await UninstallRecordAsync(s, other) < 0)
                    {
                        return;
                    }

                    host.SetHeader(categoryTitle, custom.Name);
                }
            }

            host.UpdateStatus(Text(host, "STARTING_INSTALL", "Starting install..."));

            BackupOwner owner = new BackupOwner { Platform = custom.Platform, CategoryId = custom.Category, FolderId = custom.Id.ToString() };
            BackupDecision decision = new BackupDecision();
            int index = 1;

            foreach (ListItem file in files)
            {
                host.CancellationToken.ThrowIfCancellationRequested();

                string fileName = Path.GetFileName(file.Value);
                string consolePath = file.Value;

                if (consolePath.Contains(InstallBackupPlanner.GameFolderMarker))
                {
                    await BackupOriginalAsync(s, owner, decision, fileName, consolePath);
                }

                host.UpdateStatus(Format(host, "FILE_INSTALL_LOCATION", "Installing file: {0} to {1}", TransferStatusText.FileCounter(fileName, index, files.Count), InstallBackupPlanner.ParentFolder(consolePath)));
                await UploadAsync(s, file.Name, consolePath);
                host.UpdateStatus(Text(host, "FILE_INSTALL_SUCCESS", "Successfully installed file(s)."));
                index++;
            }

            UpdateInstalled(s.Settings, s.Profile, custom.Category, categoryType, custom.Id, custom.Name, files.Count, null, true);
            _context.Save();

            host.Progress.Report(100);
            host.IsSuccessful = true;

            await PopupAsync(s, TransferStatusText.InstalledPopup(categoryTitle, custom.Name, files.Count));

            string done = Format(host, "FILES_INSTALL_SUCCESS", "Successfully installed {0} files.", files.Count);

            if (categoryType == CategoryType.Game)
            {
                done = TransferStatusText.WithSuffix(done, Text(host, "READY_TO_START_GAME", "Ready to start game."));
            }

            host.UpdateStatus(done);
        }

        private async Task UninstallCustomCore(Session s)
        {
            ITransferHost host = s.Host;
            CustomItemData custom = s.Request.CustomMod;

            if (custom == null)
            {
                throw new InvalidOperationException("No custom mod was given to uninstall.");
            }

            CategoryItem category = s.Request.Category ?? _context.Catalog.FindCategory(custom.Category);

            host.SetHeader(category != null ? category.Title : custom.Category, custom.Name);
            host.UpdateStatus(Text(host, "PREPARING_UNINSTALL", "Preparing to uninstall files..."));

            UninstallPlan plan = PlanForCustom(custom, category != null ? category.Title : custom.Category);

            int removed = await RunUninstallPlanAsync(s, plan, category, null);

            if (removed >= 0)
            {
                host.Progress.Report(100);
                host.IsSuccessful = true;
                host.UpdateStatus(Format(host, "FILES_UNINSTALL_SUCCESS", "Successfully uninstalled {0} files.", removed));
            }
        }

        private static UninstallPlan PlanForCustom(CustomItemData custom, string categoryTitle)
        {
            UninstallPlan plan = new UninstallPlan
            {
                CategoryId = custom.Category,
                CategoryTitle = categoryTitle,
                ModId = custom.Id,
                IsCustom = true,
                Name = custom.Name,
                Backup = new BackupOwner { Platform = custom.Platform, CategoryId = custom.Category, FolderId = custom.Id.ToString() }
            };

            if (custom.Files != null)
            {
                foreach (ListItem file in custom.Files)
                {
                    if (file != null && !string.IsNullOrEmpty(file.Value))
                    {
                        plan.Templates.Add(file.Value);
                    }
                }
            }

            return plan;
        }

        // ------------------------------------------------------------------------------------------------------
        // Packages
        // ------------------------------------------------------------------------------------------------------

        private async Task InstallPackageCore(Session s)
        {
            ITransferHost host = s.Host;
            PackageItemData package = s.Request.PackageItem;

            if (package == null)
            {
                throw new InvalidOperationException("No package was given to install.");
            }

            host.SetHeader(package.Category, package.Name);
            host.UpdateStatus(Text(host, "PREPARING_INSTALL", "Preparing to install files..."));

            if (string.IsNullOrEmpty(package.Url) || package.IsUrlMissing)
            {
                throw new InvalidOperationException("This package has no download address.");
            }

            // The old PackageItemData path properties throw on a null Name or ContentId. Refuse before any of them is read.
            if (!ArisenStudio.Services.Extra.NameRefusalRules.PackageReadRules.HasNameAndContentId(package.Name, package.ContentId))
            {
                host.Progress.Report(0);
                host.IsSuccessful = false;
                host.UpdateStatus("This package has no name or content ID, so it can't be installed. Install canceled.");
                return;
            }

            if (FindInstalledPackage(s.Settings, package) != null)
            {
                string question = Format(host, "FILE_REINSTALL", "{0} is already installed.\n\nDo you want to reinstall the file?", TransferStatusText.NameWithCategory(package.Name, package.Category));

                if (host.Ask(question, Text(host, "REINSTALL_FILE", "Reinstall File"), MessageBoxButtons.YesNo, MessageBoxIcon.Exclamation) == DialogResult.No)
                {
                    Canceled(s, "INSTALL_CANCELED", "Install canceled.");
                    return;
                }
            }

            string cleanName = SafePath.CleanSegment(package.Name).Trim();
            // D-109: the root is checked before anything is downloaded.
            string packageRootProblem = ConsolePathGuard.RootProblemWith(package.InstallFilePathPkg);

            if (packageRootProblem != null)
            {
                host.Progress.Report(0);
                host.IsSuccessful = false;
                host.UpdateStatus(RootRefused(host, packageRootProblem));
                return;
            }

            string downloadFolder = SafePath.ChildPath(s.Settings.PathDownloads.GetFullPath(s.Settings.PathAppData), cleanName);
            Directory.CreateDirectory(downloadFolder);

            string localPkg = SafePath.ChildPath(downloadFolder, cleanName + ".pkg");
            string localRap = SafePath.ChildPath(downloadFolder, SafePath.CleanSegment(package.ContentId).Trim() + ".rap");

            host.UpdateStatus(Format(host, "FILE_DOWNLOAD_LOCATION", "Downloading file: {0} to {1}", package.Name + ".pkg", downloadFolder));
            await DownloadFileAsync(s, package.Url, localPkg);
            host.UpdateStatus(Text(host, "FILE_DOWNLOAD_SUCCESS", "Successfully downloaded file."));

            // A null Rap means no RAP file (the old intent); the old IsRapRequired / IsRapMissing would throw on it.
            bool includeRap = ArisenStudio.Services.Extra.NameRefusalRules.PackageReadRules.IncludeRap(package.Rap, package.Url);

            if (includeRap)
            {
                host.UpdateStatus(Format(host, "FILE_DOWNLOAD_LOCATION", "Downloading file: {0} to {1}", package.ContentId + ".rap", downloadFolder));
                await DownloadFileAsync(s, package.RapUrl, localRap);
                host.UpdateStatus(Text(host, "FILE_DOWNLOAD_SUCCESS", "Successfully downloaded file."));
            }

            host.UpdateStatus(Text(host, "STARTING_INSTALL", "Starting install..."));

            string consolePkg = package.InstallFilePathPkg;
            string consoleRap = includeRap ? package.InstallFilePathRap : null;

            // Both targets are checked before the first upload, so a refused rap never leaves a half-installed package.
            if (!CanUploadTo(host, consolePkg, consolePkg) || (includeRap && !CanUploadTo(host, consoleRap, consoleRap)))
            {
                host.Progress.Report(0);
                host.IsSuccessful = false;
                return;
            }

            host.UpdateStatus(Format(host, "FILE_INSTALL_LOCATION", "Installing file: {0} to {1}", package.Name + ".pkg", InstallBackupPlanner.ParentFolder(consolePkg)));
            await UploadAsync(s, localPkg, consolePkg);
            host.UpdateStatus(Text(host, "FILE_INSTALL_SUCCESS", "Successfully installed file(s)."));

            if (includeRap)
            {
                host.UpdateStatus(Format(host, "FILE_INSTALL_LOCATION", "Installing file: {0} to {1}", package.ContentId + ".rap", InstallBackupPlanner.ParentFolder(consoleRap)));
                await UploadAsync(s, localRap, consoleRap);
                host.UpdateStatus(Text(host, "FILE_INSTALL_SUCCESS", "Successfully installed file(s)."));
            }

            RemovePackageRecord(s.Settings, package);
            s.Settings.InstalledPackages.Add(new InstalledPackageInfo
            {
                Category = package.Category,
                Name = package.Name,
                TitleId = package.TitleId,
                Region = package.Region,
                Url = package.Url,
                LocalFile = localPkg,
                DateTime = DateTime.Now
            });
            _context.Save();

            if (s.Settings.CleanUpLocalFilesAfterInstalling)
            {
                host.UpdateStatus(Text(host, "CLEANING_INSTALL_FILES", "Cleaning the local installation files..."));
                CleanUp(s.Settings.PathDownloads.GetFullPath(s.Settings.PathAppData), downloadFolder, null);
            }

            host.LocalPath = downloadFolder;
            host.Progress.Report(100);
            host.IsSuccessful = true;
            host.UpdateStatus(Text(host, "FILE_INSTALL_SUCCESS", "Successfully installed file(s)."));
        }

        private async Task UninstallPackageCore(Session s)
        {
            ITransferHost host = s.Host;
            PackageItemData package = s.Request.PackageItem;

            if (package == null)
            {
                throw new InvalidOperationException("No package was given to uninstall.");
            }

            host.SetHeader(package.Category, package.Name);
            host.UpdateStatus(Text(host, "PREPARING_UNINSTALL", "Preparing to uninstall files..."));

            if (FindInstalledPackage(s.Settings, package) == null)
            {
                string question = Format(host, "MOD_NOT_INSTALLED", "{0} is not installed on your console.\n\nDo you want to try uninstalling the file(s) anyway?", TransferStatusText.NameWithCategory(package.Name, package.Category));

                if (host.Ask(question, Text(host, "NOT_INSTALLED", "Not installed"), MessageBoxButtons.YesNo, MessageBoxIcon.Exclamation) == DialogResult.No)
                {
                    Canceled(s, "UNINSTALL_CANCELED", "Uninstall canceled.");
                    return;
                }
            }

            // The console path is built from Name; refuse a null name before the old path property reads it.
            if (!ArisenStudio.Services.Extra.NameRefusalRules.PackageReadRules.HasName(package.Name))
            {
                host.Progress.Report(0);
                host.IsSuccessful = false;
                host.UpdateStatus("This package has no name, so it can't be uninstalled. Nothing was changed on the console.");
                return;
            }

            string consolePkg = package.InstallFilePathPkg;

            // Nothing is deleted, and the record is kept, when the console path is not a safe file path.
            if (!ConsolePathGuard.IsSafeConsoleFilePath(consolePkg))
            {
                host.Progress.Report(0);
                host.UpdateStatus(SkippedUnsafeConsolePath(host, consolePkg));
                return;
            }

            host.UpdateStatus(Format(host, "FILE_UNINSTALL_LOCATION", "Uninstalling file: {0} from {1}", package.Name + ".pkg", InstallBackupPlanner.ParentFolder(consolePkg)));
            await _ftp.DeleteFileAsync(consolePkg);
            host.UpdateStatus(Text(host, "FILE_UNINSTALL_SUCCESS", "Successfully uninstalled file."));

            RemovePackageRecord(s.Settings, package);
            _context.Save();

            host.Progress.Report(100);
            host.IsSuccessful = true;
            host.UpdateStatus(Text(host, "FILE_UNINSTALL_SUCCESS", "Successfully uninstalled file."));
        }

        // ------------------------------------------------------------------------------------------------------
        // Applications (PS3)
        // ------------------------------------------------------------------------------------------------------

        private async Task InstallApplicationCore(Session s)
        {
            ITransferHost host = s.Host;
            AppItemData app = s.Request.AppItem;

            if (app == null)
            {
                throw new InvalidOperationException("No application was given to install.");
            }

            CategoryItem category = s.Request.Category ?? _context.Catalog.FindCategory(app.CategoryId);
            string categoryTitle = category != null ? category.Title : app.CategoryId;

            host.SetHeader(categoryTitle, app.Name);
            host.UpdateStatus(Text(host, "PREPARING_INSTALL", "Preparing to install files..."));

            AppItemFile file = PickAppFile(s.Request, app);

            if (file == null)
            {
                throw new InvalidOperationException("This application has no download file to install.");
            }

            // Planned before the download, so a bad name or path, or the local USB setting, fetches nothing.
            string localFile = app.LocalFilePath(file);
            AppInstallPlan plan = AppInstallPlanner.PlanInstall(app, file, localFile, s.Profile.Platform, s.Settings.InstallGameModsToUsbDevice);

            if (!plan.IsValid)
            {
                Refused(s, plan.Refusal);
                return;
            }

            // D-109: the root is checked before anything is downloaded.
            string appRootProblem = ConsolePathGuard.RootProblemWith(file.InstallPath);

            if (appRootProblem != null)
            {
                Refused(s, "Install refused: " + appRootProblem + ".");
                return;
            }

            host.UpdateStatus(Text(host, "GETTING_DOWNLOAD_FILES", "Getting archive file download link..."));
            await app.DownloadAppFile(file, host.Progress);
            host.UpdateStatus(Text(host, "ARCHIVE_DOWNLOAD_SUCCESS", "Successfully downloaded archive file."));

            // Installed already: ask before overwriting. Applications never write an installed record (see below), so this
            // only matches a record that some other item left with the same category and id.
            if (FindInstalled(s.Profile, app.CategoryId, app.Id, false) != null)
            {
                string question = Format(host, "REINSTALL_FILES", "{0} is already installed ({1}). Install it again and overwrite its files?", TransferStatusText.NameWithVersion(app.Name, app.Version), categoryTitle);

                if (host.Ask(question, Text(host, "OVERWRITE_MODS", "Overwrite Mods"), MessageBoxButtons.YesNo, MessageBoxIcon.Exclamation) == DialogResult.No)
                {
                    Canceled(s, "INSTALL_CANCELED", "Install canceled.");
                    return;
                }
            }

            // Another item of the same game is installed: offer to remove it first.
            InstalledModInfo other = FindOtherInCategory(s.Profile, app.CategoryId, app.Id, false);

            if (other != null)
            {
                string question = Format(host, "ANOTHER_MOD_INSTALLED", "{0} is installed to: {1}\n\nInstalling multiple mods for the same game can lead to problems such as conflicts.\n\nDo you want to uninstall the current files?", NameOfRecord(s, other), categoryTitle);

                if (host.Ask(question, Text(host, "OVERWRITE_MODS", "Overwrite Mods"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                {
                    if (await UninstallRecordAsync(s, other) < 0)
                    {
                        return;
                    }

                    host.SetHeader(categoryTitle, app.Name);
                }
            }

            host.UpdateStatus(Text(host, "STARTING_INSTALL", "Starting install..."));

            int index = 1;

            foreach (AppUploadStep step in plan.Uploads)
            {
                host.CancellationToken.ThrowIfCancellationRequested();

                if (!File.Exists(step.LocalFile))
                {
                    throw new IOException("The downloaded file was not found: " + step.LocalFile);
                }

                if (!CanUploadTo(host, step.ConsolePath, step.ConsolePath))
                {
                    host.Progress.Report(0);
                    host.IsSuccessful = false;
                    return;
                }

                string fileName = Path.GetFileName(step.ConsolePath);
                host.UpdateStatus(Format(host, "FILE_INSTALL_LOCATION", "Installing file: {0} to {1}", TransferStatusText.FileCounter(fileName, index, plan.Uploads.Count), InstallBackupPlanner.ParentFolder(step.ConsolePath)));
                await UploadAsync(s, step.LocalFile, step.ConsolePath);
                host.UpdateStatus(Text(host, "FILE_INSTALL_SUCCESS", "Successfully installed file(s)."));
                index++;
            }

            if (s.Settings.CleanUpLocalFilesAfterInstalling)
            {
                host.UpdateStatus(Text(host, "CLEANING_INSTALL_FILES", "Cleaning the local installation files..."));
                CleanUp(s.Settings.PathDownloads.GetFullPath(s.Settings.PathAppData), app.DownloadFilesDirectory(file), localFile);
            }

            int count = plan.Uploads.Count;
            host.Progress.Report(100);
            host.IsSuccessful = true;

            await PopupAsync(s, TransferStatusText.InstalledPopup(categoryTitle, file.Name, count));

            string done = Format(host, "FILES_INSTALL_SUCCESS", "Successfully installed {0} files.", count);

            if (category != null && category.CategoryType == CategoryType.Game)
            {
                done = TransferStatusText.WithSuffix(done, Text(host, "READY_TO_START_GAME", "Ready to start game."));
            }

            host.UpdateStatus(done);
        }

        private async Task UninstallApplicationCore(Session s)
        {
            ITransferHost host = s.Host;
            AppItemData app = s.Request.AppItem;

            if (app == null)
            {
                throw new InvalidOperationException("No application was given to uninstall.");
            }

            CategoryItem category = s.Request.Category ?? _context.Catalog.FindCategory(app.CategoryId);
            string categoryTitle = category != null ? category.Title : app.CategoryId;

            host.SetHeader(categoryTitle, app.Name);
            host.UpdateStatus(Text(host, "PREPARING_UNINSTALL", "Preparing to uninstall files..."));
            host.UpdateStatus(Text(host, "GETTING_PREVIOUS_INSTALL", "Getting previous install details..."));

            if (FindInstalled(s.Profile, app.CategoryId, app.Id, false) != null)
            {
                host.UpdateStatus(Text(host, "FOUND_PREVIOUS_INSTALL", "Found previous installation details."));
            }
            else
            {
                host.UpdateStatus(Text(host, "NO_PREVIOUS_INSTALL_FOUND", "No previous installation found.") + " " + Text(host, "GETTING_DOWNLOAD_FILES", "Getting archive file download link..."));
            }

            AppItemFile file = PickAppFile(s.Request, app);

            if (file == null)
            {
                throw new InvalidOperationException("This application has no download file to uninstall.");
            }

            AppUninstallPlan plan = AppInstallPlanner.PlanUninstall(app, file, s.Profile.Platform);

            if (!plan.IsValid)
            {
                Refused(s, plan.Refusal);
                return;
            }

            int total = plan.DeletePaths.Count + plan.RestorePaths.Count;
            int index = 1;
            int count = 0;
            bool keepRecord = false;

            foreach (string path in plan.DeletePaths)
            {
                host.CancellationToken.ThrowIfCancellationRequested();

                // A path the guard refuses is not deleted: the status line says so and the loop carries on.
                if (!ConsolePathGuard.IsSafeConsoleFilePath(path))
                {
                    keepRecord = true;
                    host.UpdateStatus(SkippedUnsafeConsolePath(host, path));
                    index++;
                    continue;
                }

                host.UpdateStatus(Format(host, "FILE_UNINSTALL_LOCATION", "Uninstalling file: {0} from {1}", TransferStatusText.FileCounter(Path.GetFileName(path), index, total), InstallBackupPlanner.ParentFolder(path)));
                await _ftp.DeleteFileAsync(path);
                host.UpdateStatus(Text(host, "FILE_UNINSTALL_SUCCESS", "Successfully uninstalled file."));
                index++;
                count++;
            }

            foreach (string path in plan.RestorePaths)
            {
                host.CancellationToken.ThrowIfCancellationRequested();

                if (await RestoreGameFileAsync(s, app, path))
                {
                    index++;
                    count++;
                }
                else
                {
                    keepRecord = true;
                }
            }

            if (keepRecord)
            {
                host.UpdateStatus(Text(host, "RECORD_KEPT_SKIPPED", "Some files were skipped, so the install record was kept."));
            }
            else
            {
                RemoveInstalled(s.Profile, app.CategoryId, app.Id, false);
                _context.Save();
            }

            await PopupAsync(s, TransferStatusText.UninstalledPopup(categoryTitle, file.Name, count));

            host.Progress.Report(100);
            host.IsSuccessful = true;
            host.UpdateStatus(Format(host, "FILES_UNINSTALL_SUCCESS", "Successfully uninstalled {0} files.", count));
        }

        // The file the user picked, or the first download file (the old install and uninstall always used the first one).
        private static AppItemFile PickAppFile(TransferRequest request, AppItemData app)
        {
            if (request.AppItemFile != null)
            {
                return request.AppItemFile;
            }

            return app.DownloadFiles != null && app.DownloadFiles.Count > 0 ? app.DownloadFiles[0] : null;
        }

        // A refusal from the planner: nothing was changed on the console, and the reason is shown.
        private static void Refused(Session s, string reason)
        {
            s.Host.Progress.Report(0);
            s.Host.IsSuccessful = false;
            s.Host.UpdateStatus(reason + " Nothing was changed on the console.");
        }

        // Puts a game-folder file back from its backup (old TransferDialog.cs:2156-2178). Returns true when it was restored.
        private async Task<bool> RestoreGameFileAsync(Session s, AppItemData app, string installPath)
        {
            ITransferHost host = s.Host;
            string name = Path.GetFileName(installPath);
            BackupFilesData store = _context.BackupFiles;
            BackupFile backup = store != null ? store.GetGameFileBackup(Platform.PS3, app.CategoryId, name, installPath) : null;

            if (backup == null)
            {
                // Old: TransferDialog.cs:1402. string.Format on NO_BACKUP_FILE ("No Backup File", en_US.resx:1407-1408) with no placeholder, caption NO_BACKUP_FILE.
                host.Ask(Format(host, "NO_BACKUP_FILE", "No Backup File", name), Text(host, "NO_BACKUP_FILE", "No Backup File"), MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                return false;
            }

            if (!File.Exists(backup.LocalPath))
            {
                // Old: TransferDialog.cs:1397 (CANT_FIND_BACKUP_FILE, en_US.resx:193-200), caption NO_BACKUP_FILE. The file is then ignored, as here (the record is kept).
                host.Ask(Format(host, "CANT_FIND_BACKUP_FILE", CantFindBackupFallback, name), Text(host, "NO_BACKUP_FILE", "No Backup File"), MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                return false;
            }

            if (!CanUploadTo(host, installPath, installPath))
            {
                return false;
            }

            host.UpdateStatus(Format(host, "INSTALLING_BACKUP_FILE_LOCATION", "Installing backup file: {0} to {1}", name, InstallBackupPlanner.ParentFolder(installPath)));
            await UploadAsync(s, backup.LocalPath, installPath);
            host.UpdateStatus(Text(host, "FILE_INSTALL_SUCCESS", "Successfully installed file(s)."));
            return true;
        }

        // ------------------------------------------------------------------------------------------------------
        // Game saves
        // ------------------------------------------------------------------------------------------------------

        private async Task InstallGameSaveCore(Session s)
        {
            ITransferHost host = s.Host;
            GameSaveItemData save = s.Request.GameSaveItem;

            if (save == null)
            {
                throw new InvalidOperationException("No game save was given to install.");
            }

            if (save.GetPlatform() != Platform.PS3)
            {
                host.UpdateStatus("This game save is not for a PS3, so nothing was installed.");
                return;
            }

            // D-85: a game save with no creator name has no download folder, so it is refused before anything is downloaded.
            if (ArisenStudio.Services.Extra.NameRefusalRules.IsEmptyCreatorName(save.CreatedBy))
            {
                host.Progress.Report(0);
                host.IsSuccessful = false;
                host.UpdateStatus("This game save has no creator name, so it can't be installed. Install canceled.");
                return;
            }

            CategoryItem category = s.Request.Category ?? _context.Catalog.FindCategory(save.CategoryId);

            if (category == null)
            {
                throw new InvalidOperationException("The category of this game save is not in the loaded database (" + save.CategoryId + ").");
            }

            host.SetHeader(category.Title, save.Name);
            host.UpdateStatus(Text(host, "PREPARING_INSTALL", "Preparing to install files..."));

            DownloadFiles files = PickFiles(s.Request, save.DownloadFiles);

            if (files == null)
            {
                Canceled(s, "NO_DOWNLOAD_FILES_SELECTED", "No archive file download selected.", "INSTALL_CANCELED", "Install canceled.");
                return;
            }

            RequireInstallPaths(files);

            // D-109: the root is checked before anything is downloaded.
            string saveRootProblem = FirstRootProblem(files.InstallPaths);

            if (saveRootProblem != null)
            {
                host.Progress.Report(0);
                host.IsSuccessful = false;
                host.UpdateStatus(RootRefused(host, saveRootProblem));
                return;
            }

            host.UpdateStatus(Text(host, "ARCHIVE_DOWNLOADING_EXTRACTING_ARCHIVE", "Downloading and extracting archive..."));

            Func<GameSaveItemData, DownloadFiles, CategoryItem, IProgress<int>, Task> download = _hooks.GameSaveArchiveDownloader;

            if (download != null)
            {
                await download(save, files, category, host.Progress);
            }
            else
            {
                await save.DownloadArchiveFiles(files, category, host.Progress);
            }

            host.UpdateStatus(Text(host, "ARCHIVE_DOWNLOAD_SUCCESS", "Successfully downloaded archive file."));

            string dataDirectory = ExistingLocalDirectory(save.DownloadDataDirectory(files, category));

            // Game save to a local USB device (old TransferDialog.cs:2319-2360). Nothing is sent to the console.
            if (s.Settings.InstallGameSavesToUsbDevice)
            {
                await InstallGameSaveToLocalUsbAsync(host, save, category, files, dataDirectory);
                return;
            }

            Resolved resolved = new Resolved();

            if (files.RequiresUsbDevice)
            {
                string ask = "Before installing this game save you must have completed the following steps:\n- Insert your USB device to any port on the console.\n- Install the Apollo Tool PKG from the Homebrew Packages category on your console to unlock, patch and resign save-game files directly on your PS3.\nThis will only work if you have your USB device connected. Click 'Yes' if you have done this. Otherwise click 'No' and this game-save will not be installed.";

                if (host.Ask(ask, "Installing Game Saves", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                {
                    Canceled(s, "INSTALL_CANCELED", "Install canceled.");
                    return;
                }

                host.UpdateStatus(Text(host, "GETTING_USB_DEVICE", "Getting USB device..."));
                resolved.Usb = await _ftp.GetUsbPathAsync();

                if (string.IsNullOrEmpty(resolved.Usb))
                {
                    Canceled(s, "NO_USB_DEVICES_CONNECTED", "No USB devices connected.", "INSTALL_CANCELED", "Install canceled.");
                    return;
                }

                host.UpdateStatus(Format(host, "FOUND_USB_DEVICE", "Found USB device: {0}", resolved.Usb));
            }

            host.UpdateStatus(Text(host, "STARTING_INSTALL", "Starting install..."));

            // Game saves never go to a game folder on the console, so there is no backup step (owner null).
            int count = await UploadFilesAsync(s, files.InstallPaths, dataDirectory, resolved, null);

            if (count == 0)
            {
                throw new InvalidOperationException("None of the downloaded files matched the install paths of this game save, so nothing was installed.");
            }

            if (s.Settings.CleanUpLocalFilesAfterInstalling)
            {
                host.UpdateStatus(Text(host, "CLEANING_INSTALL_FILES", "Cleaning the local installation files..."));
                CleanUp(s.Settings.PathDownloads.GetFullPath(s.Settings.PathAppData), dataDirectory, save.ArchiveZipFile(files, category));
            }

            host.Progress.Report(100);
            host.IsSuccessful = true;

            await PopupAsync(s, TransferStatusText.InstalledPopup(category.Title, files.Name, count));
            host.UpdateStatus(Format(host, "FILES_INSTALL_SUCCESS", "Successfully installed {0} files.", count));
        }

        // ------------------------------------------------------------------------------------------------------
        // Upload loop and backups
        // ------------------------------------------------------------------------------------------------------

        private async Task<int> UploadFilesAsync(Session s, IList<string> templates, string localDirectory, Resolved r, BackupOwner owner)
        {
            ITransferHost host = s.Host;
            string[] localFiles = Directory.GetFiles(localDirectory, "*.*", SearchOption.AllDirectories);
            BackupDecision decision = new BackupDecision();
            int index = 1;
            int count = 0;

            foreach (string template in templates)
            {
                foreach (string localFile in localFiles)
                {
                    host.CancellationToken.ThrowIfCancellationRequested();

                    string fileName = Path.GetFileName(localFile);
                    string installPath = InstallBackupPlanner.ResolveInstallPath(template, r.Region, r.UserId, r.Usb);

                    if (!InstallBackupPlanner.LocalFileMatchesInstallPath(installPath, fileName))
                    {
                        continue;
                    }

                    InstallTarget target = InstallBackupPlanner.Classify(template, installPath);

                    // A USB install with no USB device found is skipped, as the old code did.
                    if (!InstallBackupPlanner.CanInstall(target, r.Usb))
                    {
                        continue;
                    }

                    // Checked before the backup, so a refused target neither backs up nor uploads anything.
                    if (!CanUploadTo(host, template, installPath))
                    {
                        continue;
                    }

                    if (target == InstallTarget.GameFolder && owner != null)
                    {
                        await BackupOriginalAsync(s, owner, decision, fileName, installPath);
                    }

                    host.UpdateStatus(Format(host, "FILE_INSTALL_LOCATION", "Installing file: {0} to {1}", TransferStatusText.FileCounter(fileName, index, templates.Count), InstallBackupPlanner.ParentFolder(installPath)));
                    await UploadAsync(s, localFile, installPath);
                    host.UpdateStatus(Text(host, "FILE_INSTALL_SUCCESS", "Successfully installed file(s)."));

                    index++;
                    count++;
                }
            }

            return count;
        }

        private async Task UploadAsync(Session s, string localFile, string consolePath)
        {
            FtpStatus status = await _ftp.UploadFileAsync(localFile, consolePath, s.Host.Progress);

            if (status == FtpStatus.Failed)
            {
                throw new IOException("The file could not be uploaded to the console: " + consolePath);
            }
        }

        // Backs up the original game file before it is overwritten (rules: InstallBackupPlanner.PlanBackup).
        private async Task BackupOriginalAsync(Session s, BackupOwner owner, BackupDecision decision, string fileName, string installPath)
        {
            ITransferHost host = s.Host;
            BackupFilesData store = _context.BackupFiles;
            BackupFile record = store != null ? store.GetGameFileBackup(owner.Platform, owner.CategoryId, fileName, installPath) : null;
            bool hasRecord = record != null;

            bool shouldBackup = decision.Evaluate(hasRecord, s.Settings.AlwaysBackupGameFiles, delegate ()
            {
                return host.Ask(Text(host, "BACKUP_GAME_FILES", "Some game files will be overwritten. Do you want to backup the current game files? These files can be restored when uninstalling the mods."), Text(host, "BACKUP_FILES", "Backup Files"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
            });

            bool localExists = hasRecord && File.Exists(record.LocalPath);
            BackupStep step = InstallBackupPlanner.PlanBackup(shouldBackup, hasRecord, localExists);

            if (step == BackupStep.None || step == BackupStep.KeepRecord)
            {
                return;
            }

            if (store == null)
            {
                throw new InvalidOperationException("The original game file must be backed up before it is overwritten, but no backup store is connected (AdapterContext.BackupFiles). Nothing was changed on the console.");
            }

            string source = step == BackupStep.Redownload ? record.InstallPath : installPath;

            if (!await _ftp.FileExistsAsync(source))
            {
                host.UpdateStatus("There is no original file on the console to back up: " + fileName);
                return;
            }

            string localPath = InstallBackupPlanner.BackupLocalPath(UserFolders.BackupFiles, owner.FolderId, fileName);
            Directory.CreateDirectory(Path.GetDirectoryName(localPath));

            host.UpdateStatus(Format(host, "FILE_BACKUP_CREATING", "Creating backup of file: {0}", fileName));

            if (await _ftp.DownloadFileAsync(localPath, source) == FtpStatus.Failed)
            {
                throw new IOException("The original file could not be backed up: " + source);
            }

            if (step == BackupStep.CreateNew)
            {
                store.UpdateBackupFile(null, new BackupFile
                {
                    Platform = owner.Platform,
                    CategoryId = owner.CategoryId,
                    FileName = fileName,
                    LocalPath = localPath,
                    InstallPath = installPath,
                    CreatedDate = DateTime.Now
                });
            }
            else
            {
                record.LocalPath = localPath;
                record.InstallPath = installPath;
                store.UpdateBackupFile(store.BackupFiles.IndexOf(record), record);
            }

            _context.SaveBackups();
            host.UpdateStatus(Text(host, "FILE_BACKUP_CREATED", "Successfully created backup file."));
        }

        // ------------------------------------------------------------------------------------------------------
        // Uninstall
        // ------------------------------------------------------------------------------------------------------

        // Uninstalls the mod of an installed-mods record (used to replace "another mod"). Returns the file count, or -1 when canceled.
        private async Task<int> UninstallRecordAsync(Session s, InstalledModInfo record)
        {
            CategoryItem category = _context.Catalog.FindCategory(record.CategoryId);
            string categoryTitle = category != null ? category.Title : record.CategoryId;
            UninstallPlan plan;

            if (record.IsCustom)
            {
                CustomItemData custom = s.Settings.GetCustomMod(record.ModId);

                if (custom == null)
                {
                    throw new InvalidOperationException("The custom mod of the installed record no longer exists. Remove the record from Installed Files, then try again.");
                }

                plan = PlanForCustom(custom, categoryTitle);
            }
            else
            {
                if (record.DownloadFiles == null || record.DownloadFiles.InstallPaths == null)
                {
                    throw new InvalidOperationException("The installed record has no file list, so it cannot be uninstalled from here. Remove the record from Installed Files, then try again.");
                }

                plan = new UninstallPlan
                {
                    CategoryId = record.CategoryId,
                    CategoryTitle = categoryTitle,
                    ModId = record.ModId,
                    IsCustom = false,
                    Name = record.DownloadFiles.Name,
                    Files = record.DownloadFiles,
                    Backup = new BackupOwner { Platform = record.Platform, CategoryId = record.CategoryId, FolderId = record.CategoryId }
                };
                plan.Templates.AddRange(record.DownloadFiles.InstallPaths);
            }

            s.Host.UpdateStatus(Text(s.Host, "PREPARING_UNINSTALL", "Preparing to uninstall..."));
            return await RunUninstallPlanAsync(s, plan, category, null);
        }

        // Does the file work of an uninstall and removes the installed record. Returns the number of files handled, or -1 when canceled.
        private async Task<int> RunUninstallPlanAsync(Session s, UninstallPlan plan, CategoryItem category, string requestedRegion)
        {
            ITransferHost host = s.Host;
            DownloadFiles files = plan.Files;

            if (files != null && files.InstallsToRebugFolder)
            {
                host.Ask(Text(host, "CANT_UNINSTALL_CFW_FILES", "You cannot uninstall files from the firmware folder. Any missing files could impact your console performance."), Text(host, "FORBIDDEN", "Forbidden"), MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                Canceled(s, "UNINSTALL_CANCELED", "Uninstall canceled.");
                return -1;
            }

            Resolved r = new Resolved();
            bool uninstallUsbFiles = false;

            if (files != null && files.RequiresGameRegion)
            {
                string region = requestedRegion;

                if (string.IsNullOrEmpty(region))
                {
                    host.UpdateStatus(Text(host, "GETTING_GAME_REGION", "Getting game region..."));
                    region = await FindRegionAsync(s, category, plan.CategoryId);
                }

                if (string.IsNullOrEmpty(region))
                {
                    Canceled(s, "NO_GAME_REGION_SELECTED", "No game region selected.", "UNINSTALL_CANCELED", "Uninstall canceled.");
                    return -1;
                }

                r.Region = region;
                host.UpdateStatus(Format(host, "FOUND_GAME_REGION", "Found game region: {0}", region));

                if (s.Settings.RememberGameRegions)
                {
                    GameRegionPlanner.Upsert(s.Settings.GameRegionsPs3, plan.CategoryId, region);
                    _context.Save();
                }
            }

            host.Progress.Report(50);

            if (files != null && files.RequiresUserId)
            {
                r.UserId = await FindUserIdAsync(s);

                if (string.IsNullOrEmpty(r.UserId))
                {
                    Canceled(s, "NO_USER_PROFILE_SELECTED", "No user profile selected.", "UNINSTALL_CANCELED", "Uninstall canceled.");
                    return -1;
                }

                host.UpdateStatus(Format(host, "FOUND_USER_PROFILE", "Found user profile: {0}", r.UserId));
            }

            if (files != null && files.RequiresUsbDevice)
            {
                string ask = Text(host, "REQUIRES_PREVIOUS_USB_DEVICE", "Files have been installed to a USB device connected to your console. You can either uninstall them now or manually delete them.\n\nIf you would like to uninstall the files now, connect the same USB device you installed the mods to into the same port of your console and click 'Yes' to continue.\n\nIf you don't want to uninstall the files, click 'No' and all of these files will be ignored.");

                if (host.Ask(ask, Text(host, "UNINSTALL_USB_FILES", "Uninstall USB Files"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    host.UpdateStatus(Text(host, "GETTING_USB_DEVICE", "Getting USB device..."));
                    r.Usb = await _ftp.GetUsbPathAsync();

                    if (string.IsNullOrEmpty(r.Usb))
                    {
                        Canceled(s, "NO_USB_DEVICE_FOUND", "No USB device found.", "UNINSTALL_CANCELED", "Uninstall canceled.");
                        return -1;
                    }

                    host.UpdateStatus(Format(host, "FOUND_USB_DEVICE", "Found USB device: {0}", r.Usb));
                    uninstallUsbFiles = true;
                }
            }

            int index = 1;
            int count = 0;
            int total = plan.Templates.Count;

            // Any path that is skipped keeps the installed record, so the record still names what is on the console.
            bool keepRecord = false;

            // Files first.
            foreach (string template in plan.Templates)
            {
                host.CancellationToken.ThrowIfCancellationRequested();

                string installPath = InstallBackupPlanner.ResolveInstallPath(template, r.Region, r.UserId, r.Usb);

                if (!Path.HasExtension(installPath))
                {
                    continue;
                }

                string name = Path.GetFileName(installPath);
                string parent = InstallBackupPlanner.ParentFolder(installPath);
                InstallTarget target = InstallBackupPlanner.Classify(template, installPath);

                if (target == InstallTarget.GameFolder)
                {
                    // A game file is put back from the backup; there is nothing to delete. A refused target is not restored to.
                    if (!CanUploadTo(host, template, installPath))
                    {
                        keepRecord = true;
                        continue;
                    }

                    BackupFilesData store = _context.BackupFiles;
                    BackupFile backup = store != null ? store.GetGameFileBackup(plan.Backup.Platform, plan.Backup.CategoryId, name, installPath) : null;

                    if (backup == null || !File.Exists(backup.LocalPath))
                    {
                        keepRecord = true;
                    }

                    if (backup != null && File.Exists(backup.LocalPath))
                    {
                        host.UpdateStatus(Format(host, "INSTALLING_BACKUP_FILE_LOCATION", "Installing backup file: {0} to {1}", TransferStatusText.FileCounter(name, index, total), parent));
                        await UploadAsync(s, backup.LocalPath, installPath);
                        host.UpdateStatus(Text(host, "FILE_INSTALL_SUCCESS", "Successfully installed file(s)."));
                        index++;
                        count++;
                    }
                    else if (backup != null)
                    {
                        host.Ask(Format(host, "CANT_FIND_BACKUP_FILE", CantFindBackupFallback, name), Text(host, "NO_BACKUP_FILE", "No Backup File"), MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                    }
                    else
                    {
                        host.Ask("There is no backup of " + name + ", so the original game file could not be restored.", Text(host, "NO_BACKUP_FILE", "No backup file"), MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                    }
                }
                else if (target == InstallTarget.UsbDevice)
                {
                    if (uninstallUsbFiles)
                    {
                        if (!ConsolePathGuard.IsSafeConsoleFilePath(installPath))
                        {
                            keepRecord = true;
                            host.UpdateStatus(SkippedUnsafeConsolePath(host, installPath));
                            continue;
                        }

                        host.UpdateStatus(Format(host, "FILE_UNINSTALL_LOCATION", "Uninstalling file: {0} from {1}", TransferStatusText.FileCounter(name, index, total), parent));
                        await _ftp.DeleteFileAsync(installPath);
                        host.UpdateStatus(Text(host, "FILE_UNINSTALL_SUCCESS", "Successfully uninstalled file."));
                        index++;
                        count++;
                    }
                }
                else
                {
                    if (!ConsolePathGuard.IsSafeConsoleFilePath(installPath))
                    {
                        keepRecord = true;
                        host.UpdateStatus(SkippedUnsafeConsolePath(host, installPath));
                        continue;
                    }

                    host.UpdateStatus(Format(host, "FILE_UNINSTALL_LOCATION", "Uninstalling file: {0} from {1}", TransferStatusText.FileCounter(name, index, total), parent));
                    await _ftp.DeleteFileAsync(installPath);
                    host.UpdateStatus(Text(host, "FILE_UNINSTALL_SUCCESS", "Successfully uninstalled file."));
                    index++;
                    count++;
                }
            }

            // Then folders (a path with no file extension is a folder).
            foreach (string template in plan.Templates)
            {
                string installPath = InstallBackupPlanner.ResolveInstallPath(template, r.Region, r.UserId, r.Usb);

                if (Path.HasExtension(installPath))
                {
                    continue;
                }

                if (!IsSafeToDeleteFolder(installPath))
                {
                    keepRecord = true;
                    host.UpdateStatus(SkippedUnsafeConsolePath(host, installPath));
                    continue;
                }

                host.UpdateStatus(Format(host, "FOLDER_DELETING", "Deleting folder: {0}", installPath));
                await _ftp.DeleteDirectoryAsync(installPath);
                host.UpdateStatus(Text(host, "FOLDER_DELETE_SUCCESS", "Successfully deleted folder."));
            }

            // Empty folders left in /dev_hdd0/tmp/.
            foreach (string template in plan.Templates)
            {
                string installPath = InstallBackupPlanner.ResolveInstallPath(template, r.Region, r.UserId, r.Usb);

                if (!TransferFileRules.IsTmpFolderPath(installPath))
                {
                    continue;
                }

                if (!IsSafeToDeleteFolder(installPath))
                {
                    keepRecord = true;
                    host.UpdateStatus(SkippedUnsafeConsolePath(host, installPath));
                    continue;
                }

                if (await _ftp.DirectoryExistsAsync(installPath) && await _ftp.IsDirectoryEmptyAsync(installPath))
                {
                    host.UpdateStatus(Format(host, "FOLDER_DELETING", "Deleting folder: {0}", installPath));
                    await _ftp.DeleteDirectoryAsync(installPath);
                    host.UpdateStatus(Text(host, "FOLDER_DELETE_SUCCESS", "Successfully deleted folder."));
                }
            }

            if (keepRecord)
            {
                host.UpdateStatus(Text(host, "RECORD_KEPT_SKIPPED", "Some files were skipped, so the install record was kept."));
            }
            else
            {
                RemoveInstalled(s.Profile, plan.CategoryId, plan.ModId, plan.IsCustom);
                _context.Save();
            }

            await PopupAsync(s, TransferStatusText.UninstalledPopup(plan.CategoryTitle, plan.Name, count));

            return count;
        }

        // The first install path whose root is not allowed (D-109), or null when every root is allowed. Checked before
        // anything is downloaded or uploaded, so a refused root changes nothing.
        private static string FirstRootProblem(IList<string> installPaths)
        {
            if (installPaths == null)
            {
                return null;
            }

            foreach (string path in installPaths)
            {
                string problem = ConsolePathGuard.RootProblemWith(path);

                if (problem != null)
                {
                    return problem;
                }
            }

            return null;
        }

        // The status line for an install refused by the root check. Nothing was downloaded or changed on the console.
        private static string RootRefused(ITransferHost host, string reason)
        {
            return Format(host, "INSTALL_ROOT_REFUSED", "Install refused: {0}. Nothing was downloaded or changed on the console.", reason);
        }

        // A folder delete is allowed only when ConsolePathGuard accepts the folder: a root under /dev_hdd0/ or a USB port,
        // no '..', no unfilled placeholder, and at least three segments, so "/dev_hdd0/game/" (every game) and
        // "/dev_hdd0/home/" (every user) are refused. The usual folder notation ends with a slash ("/dev_hdd0/game/BLUS30001/"),
        // so that one slash is removed before the check; a second trailing slash is still refused.
        private static bool IsSafeToDeleteFolder(string path)
        {
            return ConsolePathGuard.IsSafeConsoleFolder(ConsolePathGuard.WithoutTrailingSlash(path));
        }

        // The status line for a console path that is refused. Nothing is deleted and the transfer carries on.
        private static string SkippedUnsafeConsolePath(ITransferHost host, string path)
        {
            return Format(host, "SKIPPED_UNSAFE_CONSOLE_PATH", "Skipped deleting {0}: it is not a safe path to delete on the console.", path);
        }

        // Whether a console upload may go ahead (ConsolePathGuardUpload). A refused target gets a status line and is not
        // uploaded to; the transfer carries on. The template is the install path as written, before its placeholders are filled.
        private static bool CanUploadTo(ITransferHost host, string template, string consolePath)
        {
            string reason = ConsolePathGuardUpload.UploadProblemWith(template, consolePath);

            if (reason == null)
            {
                return true;
            }

            host.UpdateStatus(SkippedUnsafeUploadTarget(host, consolePath, reason));
            return false;
        }

        // The status line for an upload target that is refused. Nothing is uploaded and the transfer carries on.
        private static string SkippedUnsafeUploadTarget(ITransferHost host, string path, string reason)
        {
            return Format(host, "SKIPPED_UNSAFE_UPLOAD_TARGET", "Skipped uploading to {0}: {1}. Nothing was uploaded.", path, reason);
        }

        // ------------------------------------------------------------------------------------------------------
        // Region, user, files, records
        // ------------------------------------------------------------------------------------------------------

        private async Task<string> FindRegionAsync(Session s, CategoryItem category, string categoryId)
        {
            string saved = GameRegionPlanner.FindRemembered(s.Settings.GameRegionsPs3, categoryId, s.Settings.RememberGameRegions);

            if (!string.IsNullOrEmpty(saved))
            {
                return saved;
            }

            Func<CategoryItem, ITransferHost, Task<string>> choose = _hooks.ChooseGameRegion;

            if (choose == null)
            {
                throw new InvalidOperationException("No game region is saved for this game, and no region picker is connected. Save the region with the Game Regions tool first. Nothing was changed on the console.");
            }

            return await choose(category, s.Host);
        }

        private async Task<string> FindUserIdAsync(Session s)
        {
            s.Host.UpdateStatus(Text(s.Host, "GETTING_USER_PROFILE", "Getting user profile..."));

            List<ListItem> profiles = await _ftp.GetUserProfilesAsync();

            if (profiles.Count == 0)
            {
                throw new InvalidOperationException("No user profiles were found on the console under " + ConsolePaths.HomeFolder + ".");
            }

            Func<IList<ListItem>, ITransferHost, Task<string>> choose = _hooks.ChooseUserProfile;

            if (choose != null)
            {
                return await choose(profiles, s.Host);
            }

            if (profiles.Count == 1)
            {
                return profiles[0].Value;
            }

            throw new InvalidOperationException("The console has " + profiles.Count + " user profiles and no profile picker is connected, so the install cannot choose one. Nothing was changed on the console.");
        }

        private static void RegionRefused(Session s, GameRegionFailure failure)
        {
            ITransferHost host = s.Host;
            host.Progress.Report(0);

            switch (failure)
            {
                case GameRegionFailure.NotSupported:
                    host.UpdateStatus(Text(host, "NOT_SUPPORTED_GAME_REGION", "Game region isn't supported.") + " " + Text(host, "INSTALL_CANCELED", "Installation canceled."));
                    break;
                case GameRegionFailure.NoRegionFolder:
                    host.UpdateStatus(Text(host, "NO_GAME_REGION_FOUND", "Game region cannot be found on console.") + " " + Text(host, "INSTALL_CANCELED", "Installation canceled."));
                    host.Ask(Text(host, "NO_GAME_REGION_FOLDER_FOUND", "Unable to find the game update folder for this region.\n\nInstall the correct mods for this game or choose a different game region."), Text(host, "ERROR", "Error"), MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                    break;
                default:
                    host.UpdateStatus(Text(host, "NO_GAME_REGION_SELECTED", "No game region selected.") + " " + Text(host, "INSTALL_CANCELED", "Installation canceled."));
                    break;
            }
        }

        private static DownloadFiles PickFiles(TransferRequest request, IList<DownloadFiles> list)
        {
            if (request.DownloadFiles != null)
            {
                return request.DownloadFiles;
            }

            return list != null && list.Count == 1 ? list[0] : null;
        }

        private static void RequireInstallPaths(DownloadFiles files)
        {
            if (files.InstallPaths == null || files.InstallPaths.Count == 0)
            {
                throw new InvalidOperationException("The download file '" + files.Name + "' has no install paths.");
            }
        }

        /// <summary>
        /// Mod install to a local USB device (MW1-039, cross-area GRANT 5). Old TransferDialog.cs:715-768: the USB devices are
        /// listed, one is chosen, and the install files are copied to <c>&lt;device&gt;Mods\&lt;category&gt;\&lt;mod&gt;\</c>. Files are
        /// matched by name, as the old code did. Nothing is written to the console. Needs a device and a desktop:
        /// UNVERIFIED (needs hardware/desktop).
        /// </summary>
        private async Task InstallModToLocalUsbAsync(ITransferHost host, ModItemData mod, CategoryItem category, DownloadFiles files, string dataDirectory)
        {
            IList<ListItem> devices = RemovableMountsIo.GetUsbDevices();

            if (devices == null || devices.Count == 0)
            {
                host.Progress.Report(0);
                host.IsSuccessful = false;
                host.UpdateStatus("No USB devices found. Insert a USB device and try again. Install canceled.");
                return;
            }

            string root = _hooks.ChooseLocalUsbRoot == null ? null : await _hooks.ChooseLocalUsbRoot(devices, host);

            if (string.IsNullOrEmpty(root))
            {
                host.Progress.Report(0);
                host.IsSuccessful = false;
                host.UpdateStatus("No USB device selected. Install canceled.");
                return;
            }

            if (!Directory.Exists(dataDirectory))
            {
                host.Progress.Report(0);
                host.IsSuccessful = false;
                host.UpdateStatus("The downloaded files were not found. Install canceled.");
                return;
            }

            string destination = TransferLocalPaths.UsbInstallFolder(
                root,
                "Mods",
                ArisenStudio.Forms.Tools.ToolFormSupport.RemoveInvalidFileNameChars(category.Title),
                ArisenStudio.Forms.Tools.ToolFormSupport.RemoveInvalidFileNameChars(mod.Name));

            _ = Directory.CreateDirectory(destination);

            int copied = 0;
            string[] localFiles = Directory.GetFiles(dataDirectory, "*.*", SearchOption.AllDirectories);

            foreach (string installFile in files.InstallPaths)
            {
                foreach (string localFile in localFiles)
                {
                    string localName = Path.GetFileName(localFile);

                    if (installFile.EndsWith(localName, StringComparison.Ordinal))
                    {
                        File.Copy(localFile, Path.Combine(destination, localName), true);
                        copied++;
                    }
                }
            }

            host.Progress.Report(100);
            host.IsSuccessful = true;
            host.UpdateStatus("Installed " + copied + " file(s) to " + destination);
        }

        /// <summary>
        /// PS4 application to a local USB device (old TransferDialog.cs:1869; cross-area, Delaunay, GRANT 14). Gated like the old
        /// code by the "install to USB" setting; without it the PS4 message is shown, as before. The application is downloaded
        /// first (as the old code did), the USB device is chosen with the existing picker hook, the destination and the files are
        /// planned and checked (Ps4UsbCopyRules), an existing file is replaced only when the user says yes, and the files are
        /// copied with progress and cancel. Nothing is deleted or moved, and nothing is sent to a console. The old code deleted the
        /// downloaded archive afterwards when the clean-up setting was on; this copy does not (no deletes in this path).
        /// UNVERIFIED: needs a PS4 homebrew package and a USB device.
        /// </summary>
        private async Task InstallPs4ApplicationToUsbAsync(TransferRequest request, ITransferHost host)
        {
            AppItemData app = request.AppItem;

            if (request.Settings == null || !request.Settings.InstallGameModsToUsbDevice)
            {
                host.Progress.Report(0);
                host.IsSuccessful = false;
                host.UpdateStatus(Ps4Message);
                return;
            }

            AppItemFile file = request.AppItemFile;

            if (file == null && app.DownloadFiles != null && app.DownloadFiles.Count > 0)
            {
                file = app.DownloadFiles[0];
            }

            if (file == null)
            {
                host.Progress.Report(0);
                host.IsSuccessful = false;
                host.UpdateStatus("There is no application or download file to install. Install canceled.");
                return;
            }

            try
            {
                host.UpdateStatus(Text(host, "PREPARING_INSTALL", "Preparing to install files..."));
                // The archive this install downloads, recorded before the download. The clean-up deletes only this exact file.
                string recordedArchive = app.LocalFilePath(file);
                await app.DownloadAppFile(file, host.Progress);

                string dataDirectory = app.DownloadFilesDirectory(file);

                if (!Directory.Exists(dataDirectory))
                {
                    host.Progress.Report(0);
                    host.IsSuccessful = false;
                    host.UpdateStatus("The downloaded files were not found. Install canceled.");
                    return;
                }

                host.UpdateStatus(Text(host, "GETTING_USB_DEVICE", "Getting USB device..."));
                IList<ListItem> devices = RemovableMountsIo.GetUsbDevices();

                if (devices == null || devices.Count == 0)
                {
                    host.Progress.Report(0);
                    host.IsSuccessful = false;
                    host.UpdateStatus(Text(host, "NO_USB_DEVICES_CONNECTED", "No USB devices connected.") + " " + Text(host, "INSTALL_CANCELED", "Installation canceled."));
                    return;
                }

                string root = _hooks.ChooseLocalUsbRoot == null ? null : await _hooks.ChooseLocalUsbRoot(devices, host);

                if (string.IsNullOrEmpty(root))
                {
                    host.Progress.Report(0);
                    host.IsSuccessful = false;
                    host.UpdateStatus(Text(host, "NO_USB_DEVICE_SELECTED", "No USB device selected.") + " " + Text(host, "INSTALL_CANCELED", "Installation canceled."));
                    return;
                }

                string destination = Ps4UsbCopyRules.DestinationFolder(root, request.Category != null ? request.Category.Title : string.Empty, app.Name);
                string[] sources = Directory.GetFiles(dataDirectory, "*.*", SearchOption.AllDirectories);
                string problem;
                IList<Ps4UsbCopyItem> plan = Ps4UsbCopyRules.BuildPlan(root, destination, sources, File.Exists, out problem);

                if (problem != null)
                {
                    host.Progress.Report(0);
                    host.IsSuccessful = false;
                    host.UpdateStatus(problem + " " + Text(host, "INSTALL_CANCELED", "Installation canceled."));
                    return;
                }

                bool overwrite = false;

                if (Ps4UsbCopyRules.AnyExisting(plan))
                {
                    overwrite = host.Ask(
                        Text(host, "OVERWRITE_FILES_QUESTION", "Some files are already on the USB device. Replace them? Choose No to keep them and copy only the new files."),
                        Text(host, "OVERWRITE_FILES", "Overwrite files"),
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question) == DialogResult.Yes;
                }

                host.UpdateStatus(Text(host, "STARTING_INSTALL", "Starting install..."));

                Ps4UsbCopyResult result = Ps4UsbCopier.Copy(plan, destination, overwrite, delegate (int index, int total, string name)
                {
                    host.Progress.Report(total > 0 ? (int)(100L * index / total) : 0);
                    host.UpdateStatus(Format(host, "FILE_INSTALL_LOCATION", "Installing file: {0} to {1}", TransferStatusText.FileCounter(name, index, total), destination));
                }, host.CancellationToken);

                // Clean-up, as the old code did (TransferDialog.cs:1889-1897, under CleanUpLocalFilesAfterInstalling). Only after every
                // file was copied and verified by size, only the downloaded folder and archive of this install, and only inside the
                // downloads folder. Nothing on the USB device is touched. A refused or failed clean-up deletes nothing more.
                if (request.Settings.CleanUpLocalFilesAfterInstalling && result.Skipped == 0 && Ps4UsbCopier.VerifyCopies(plan))
                {
                    CleanUpPs4Download(host, request, app, file, dataDirectory, recordedArchive);
                }

                host.Progress.Report(100);
                host.LocalPath = destination;
                host.IsSuccessful = true;

                string done = Format(host, "FILES_INSTALL_SUCCESS", "Successfully installed {0} files.", result.Copied);

                if (result.Skipped > 0)
                {
                    done = done + " " + result.Skipped + " existing file(s) were kept.";
                }

                host.UpdateStatus(done);
            }
            catch (OperationCanceledException)
            {
                host.Progress.Report(0);
                host.IsSuccessful = false;
                host.UpdateStatus(Text(host, "INSTALL_CANCELED", "Installation canceled."));
            }
            catch (Exception ex)
            {
                // Includes Ps4UsbCopyException: its message names the file that failed.
                host.Progress.Report(0);
                host.IsSuccessful = false;
                host.UpdateStatus(ex.Message, ex);
            }
        }

        /// <summary>
        /// Deletes the downloaded folder and archive of one PS4 install (old TransferDialog.cs:1893-1897). Each path is checked
        /// first (Ps4UsbCopyRules.CanDeleteDownloadFolder: inside the downloads folder; CanDeleteArchiveFile: exactly the archive
        /// recorded before the download). A refused path is
        /// not deleted. A failure is reported and does not undo the copy. Nothing on the USB device is touched.
        /// </summary>
        private void CleanUpPs4Download(ITransferHost host, TransferRequest request, AppItemData app, AppItemFile file, string dataDirectory, string recordedArchive)
        {
            string downloadsRoot = request.Settings.PathDownloads.GetFullPath(request.Settings.PathAppData);
            string archive = app.LocalFilePath(file);

            if (!Ps4UsbCopyRules.CanDeleteDownloadFolder(downloadsRoot, dataDirectory) || !Ps4UsbCopyRules.CanDeleteArchiveFile(downloadsRoot, archive, recordedArchive))
            {
                // Refused: nothing is deleted. Silent, as the old code was silent about its clean-up.
                return;
            }

            try
            {
                host.UpdateStatus(Text(host, "CLEANING_INSTALL_FILES", "Cleaning the local installation files..."));

                if (Directory.Exists(dataDirectory))
                {
                    Directory.Delete(dataDirectory, true);
                }

                if (File.Exists(archive))
                {
                    File.Delete(archive);
                }
            }
            catch (Exception ex)
            {
                host.UpdateStatus(ex.Message, ex);
            }
        }

        /// <summary>
        /// Game save to a local USB device (old TransferDialog.cs:2319-2360). The device is chosen with the picker hook, and the save
        /// files whose names match the install paths are copied to <c>&lt;device&gt;Game Saves\&lt;category&gt;\&lt;save&gt;\</c>, matched by name
        /// and overwritten without a prompt, as the old code did (parity). Nothing is written to the console.
        /// UNVERIFIED: needs a USB device and a desktop.
        /// </summary>
        private async Task InstallGameSaveToLocalUsbAsync(ITransferHost host, GameSaveItemData save, CategoryItem category, DownloadFiles files, string dataDirectory)
        {
            IList<ListItem> devices = RemovableMountsIo.GetUsbDevices();

            if (devices == null || devices.Count == 0)
            {
                host.Progress.Report(0);
                host.IsSuccessful = false;
                host.UpdateStatus("No USB devices found. Insert a USB device and try again. Install canceled.");
                return;
            }

            string root = _hooks.ChooseLocalUsbRoot == null ? null : await _hooks.ChooseLocalUsbRoot(devices, host);

            if (string.IsNullOrEmpty(root))
            {
                host.Progress.Report(0);
                host.IsSuccessful = false;
                host.UpdateStatus("No USB device selected. Install canceled.");
                return;
            }

            if (!Directory.Exists(dataDirectory))
            {
                host.Progress.Report(0);
                host.IsSuccessful = false;
                host.UpdateStatus("The downloaded files were not found. Install canceled.");
                return;
            }

            string destination = TransferLocalPaths.UsbInstallFolder(
                root,
                "Game Saves",
                ArisenStudio.Forms.Tools.ToolFormSupport.RemoveInvalidFileNameChars(category.Title),
                ArisenStudio.Forms.Tools.ToolFormSupport.RemoveInvalidFileNameChars(save.Name));

            _ = Directory.CreateDirectory(destination);

            int copied = 0;
            string[] localFiles = Directory.GetFiles(dataDirectory, "*.*", SearchOption.AllDirectories);

            foreach (string installFile in files.InstallPaths)
            {
                foreach (string localFile in localFiles)
                {
                    string localName = Path.GetFileName(localFile);

                    if (installFile.EndsWith(localName, StringComparison.Ordinal))
                    {
                        File.Copy(localFile, Path.Combine(destination, localName), true);
                        copied++;
                    }
                }
            }

            host.Progress.Report(100);
            host.LocalPath = destination;
            host.IsSuccessful = true;
            host.UpdateStatus("Installed " + copied + " file(s) to " + destination);
        }

        // The data layer builds some local paths with backslashes, which on Linux are not separators. Use the path as built
        // when it exists, else the same path with the platform separator.
        private static string ExistingLocalDirectory(string path)
        {
            if (Directory.Exists(path))
            {
                return path;
            }

            string alternative = path.Replace('\\', Path.DirectorySeparatorChar);

            if (Directory.Exists(alternative))
            {
                return alternative;
            }

            throw new DirectoryNotFoundException("The downloaded files were not found at: " + path);
        }

        private static void CleanUp(string downloadsRoot, string directory, string archiveFile)
        {
            try
            {
                // Only a folder strictly inside the downloads folder may be deleted. Anything else is left alone.
                if (Directory.Exists(directory) && SafePath.IsSafeToDeleteDirectory(downloadsRoot, directory))
                {
                    Directory.Delete(directory, true);
                }

                if (!string.IsNullOrEmpty(archiveFile))
                {
                    string file = File.Exists(archiveFile) ? archiveFile : archiveFile.Replace('\\', Path.DirectorySeparatorChar);

                    if (File.Exists(file))
                    {
                        SafePath.EnsureUnderRoot(downloadsRoot, file);
                        File.Delete(file);
                    }
                }
            }
            catch (Exception)
            {
                // Clean-up is best effort, as it was in the old dialog.
            }
        }

        private async Task DownloadFileAsync(Session s, string url, string localFile)
        {
            Func<string, string, ITransferHost, Task<bool>> download = _hooks.FileDownloader;
            bool ok;

            if (download != null)
            {
                ok = await download(url, localFile, s.Host);
            }
            else
            {
                ok = await HttpExtensions.DownloadFileAsync(url, localFile, s.Host.Progress, s.Host.SetSizeText, s.Host.SetSizeVisible, s.Host.CancellationToken);
            }

            if (!ok)
            {
                throw new OperationCanceledException("The download did not finish.");
            }
        }

        private static InstalledModInfo FindInstalled(ConsoleProfile profile, string categoryId, int modId, bool isCustom)
        {
            if (profile == null || profile.InstalledMods == null)
            {
                return null;
            }

            return profile.InstalledMods.Find(delegate (InstalledModInfo x)
            {
                return x != null && x.ModId == modId && x.IsCustom == isCustom && AdapterMap.Same(x.CategoryId, categoryId);
            });
        }

        // A record of the same game that is not the mod being installed.
        private static InstalledModInfo FindOtherInCategory(ConsoleProfile profile, string categoryId, int modId, bool isCustom)
        {
            if (profile == null || profile.InstalledMods == null)
            {
                return null;
            }

            return profile.InstalledMods.Find(delegate (InstalledModInfo x)
            {
                return x != null && AdapterMap.Same(x.CategoryId, categoryId) && !(x.ModId == modId && x.IsCustom == isCustom);
            });
        }

        private string NameOfRecord(Session s, InstalledModInfo record)
        {
            if (!string.IsNullOrEmpty(record.Name))
            {
                return record.Name;
            }

            if (record.IsCustom)
            {
                CustomItemData custom = s.Settings.GetCustomMod(record.ModId);
                return custom != null ? custom.Name : "(custom mod " + record.ModId + ")";
            }

            ModItemData mod = _context.Catalog.FindMod(record.Platform, record.ModId, record.CategoryId);
            return mod != null ? mod.Name : (record.DownloadFiles != null ? record.DownloadFiles.Name : "(mod " + record.ModId + ")");
        }

        // Same effect as SettingsData.UpdateInstalledMods, plus the mod name, and null-safe.
        private static void UpdateInstalled(SettingsData settings, ConsoleProfile profile, string categoryId, CategoryType categoryType, int modId, string name, int totalFiles, DownloadFiles files, bool isCustom)
        {
            RemoveInstalled(profile, categoryId, modId, isCustom);

            profile.InstalledMods.Add(new InstalledModInfo
            {
                Platform = profile.Platform,
                CategoryId = categoryId,
                CategoryType = categoryType,
                ModId = modId,
                Name = name,
                TotalFiles = totalFiles,
                DateInstalled = DateTime.Now,
                DownloadFiles = files,
                IsCustom = isCustom
            });
        }

        private static void RemoveInstalled(ConsoleProfile profile, string categoryId, int modId, bool isCustom)
        {
            if (profile.InstalledMods == null)
            {
                profile.InstalledMods = new List<InstalledModInfo>();
                return;
            }

            profile.InstalledMods.RemoveAll(delegate (InstalledModInfo x)
            {
                return x != null && x.ModId == modId && x.IsCustom == isCustom && AdapterMap.Same(x.CategoryId, categoryId);
            });
        }

        private static InstalledPackageInfo FindInstalledPackage(SettingsData settings, PackageItemData package)
        {
            if (settings.InstalledPackages == null)
            {
                return null;
            }

            return settings.InstalledPackages.Find(delegate (InstalledPackageInfo x)
            {
                return x != null && string.Equals(x.Category, package.Category, StringComparison.Ordinal)
                    && string.Equals(x.Url, package.Url, StringComparison.Ordinal);
            });
        }

        private static void RemovePackageRecord(SettingsData settings, PackageItemData package)
        {
            if (settings.InstalledPackages == null)
            {
                settings.InstalledPackages = new List<InstalledPackageInfo>();
                return;
            }

            settings.InstalledPackages.RemoveAll(delegate (InstalledPackageInfo x)
            {
                return x != null && string.Equals(x.Category, package.Category, StringComparison.Ordinal)
                    && string.Equals(x.Url, package.Url, StringComparison.Ordinal);
            });
        }

        // webMAN popup on the console screen. Best effort and off the calling thread (the call is a plain HTTP request).
        private async Task PopupAsync(Session s, string message)
        {
            Func<ConsoleProfile, bool> present = _hooks.IsWebManInstalled;

            if (present == null || !present(s.Profile) || string.IsNullOrEmpty(s.Profile.Address))
            {
                return;
            }

            string address = s.Profile.Address;

            try
            {
                await Task.Run(delegate () { WebManExtensions.NotifyPopup(address, message); });
            }
            catch (Exception)
            {
                // A popup that does not show is not a failed install.
            }
        }

        // ------------------------------------------------------------------------------------------------------
        // Text
        // ------------------------------------------------------------------------------------------------------

        private static string Text(ITransferHost host, string key, string fallback)
        {
            return host.GetText(key, fallback);
        }

        // string.Format on a language string; falls back to the English pattern if the language string has the wrong placeholders.
        private static string Format(ITransferHost host, string key, string fallback, params object[] args)
        {
            try
            {
                return string.Format(host.GetText(key, fallback), args);
            }
            catch (FormatException)
            {
                return string.Format(fallback, args);
            }
        }

        private static void Canceled(Session s, string key, string fallback)
        {
            s.Host.Progress.Report(0);
            s.Host.UpdateStatus(Text(s.Host, key, fallback));
        }

        private static void Canceled(Session s, string key1, string fallback1, string key2, string fallback2)
        {
            s.Host.Progress.Report(0);
            s.Host.UpdateStatus(Text(s.Host, key1, fallback1) + " " + Text(s.Host, key2, fallback2));
        }

        private static void Failed(Session s, Exception ex, string key, string fallback)
        {
            s.Host.Progress.Report(0);
            s.Host.IsSuccessful = false;
            s.Host.UpdateStatus(Format(s.Host, key, fallback, ex.Message), ex);
        }
    }
}

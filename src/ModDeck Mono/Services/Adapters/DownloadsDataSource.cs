using System;
using System.Collections.Generic;
using System.IO;
using ArisenStudio.Extensions;
using ArisenStudio.Forms.Pages;
using ArisenStudio.Io;
using ArisenStudio.Models.Database;
using ArisenStudio.Models.Resources;

namespace ArisenStudio.Services.Adapters
{
    /// <summary>
    /// <see cref="IDownloadsDataSource"/> over <c>SettingsData.DownloadedMods</c>, joined with the loaded catalog.
    /// Real. A download whose mod is not in the catalog (database not loaded, or the mod was removed online) is still
    /// listed, using what the record itself holds, so the user can delete it. No network.
    /// </summary>
    public sealed class DownloadsDataSource : IDownloadsDataSource
    {
        /// <summary>The old FILE_MISSING text (Languages/en_US.resx), shown in brackets after the file name.</summary>
        internal const string MissingFileText = "File Missing";

        private readonly AdapterContext _context;

        /// <summary>
        /// Region text of a download row (pure; checked in Tests/SelfCheck/DownloadsMissingFileChecks.cs). A package row shows
        /// "n/a" when the region is empty; a mod row shows the stored region as it is (old MainWindow.cs LoadDownloads).
        /// </summary>
        internal static string RegionText(bool isPackageRow, string region)
        {
            string value = region ?? string.Empty;
            return isPackageRow && value.Length == 0 ? "n/a" : value;
        }

        /// <summary>Marks a file name whose file is missing (pure; checked in Tests/SelfCheck/DownloadsMissingFileChecks.cs).</summary>
        internal static string MarkMissing(string fileName)
        {
            return fileName + " (" + MissingFileText + ")";
        }

        public DownloadsDataSource(AdapterContext context)
        {
            if (context == null)
            {
                throw new ArgumentNullException("context");
            }

            _context = context;
        }

        public IList<DownloadRowInfo> GetDownloads()
        {
            List<DownloadRowInfo> rows = new List<DownloadRowInfo>();
            // Read path: no settings loaded yet (start-up) means an empty list, not a null reference.
            SettingsData settings = _context.Settings ?? new SettingsData();

            if (settings.DownloadedMods == null)
            {
                return rows;
            }

            foreach (DownloadedItem item in settings.DownloadedMods)
            {
                if (item == null)
                {
                    continue;
                }

                rows.Add(BuildRow(item));
            }

            return rows;
        }

        private DownloadRowInfo BuildRow(DownloadedItem item)
        {
            DatabaseCatalog catalog = _context.Catalog;
            DownloadFiles file = item.DownloadFile;

            string modType = string.Empty;
            // Old MainWindow.cs LoadDownloads: a mod row shows the region as stored, a package row shows "n/a" when it is empty.
            bool isPackageRow = false;
            string region = file != null && file.Region != null ? file.Region : string.Empty;
            string version = file != null ? file.Version : string.Empty;
            string fileName = file != null && !string.IsNullOrEmpty(file.Name)
                ? file.Name
                : (string.IsNullOrEmpty(item.FilePath) ? string.Empty : Path.GetFileName(item.FilePath));

            ModItemData mod = catalog.FindMod(item.Platform, item.ModId, item.CategoryId);

            if (mod != null)
            {
                modType = mod.ModType ?? string.Empty;
            }
            else if (item.Platform == Platform.PS4)
            {
                AppItemData app = catalog.FindApp(item.ModId, item.CategoryId);

                if (app != null && string.IsNullOrEmpty(fileName))
                {
                    fileName = app.Name;
                }
            }
            else if (!string.IsNullOrEmpty(item.Url) && catalog.PackagesPs3 != null)
            {
                foreach (PackageItemData package in catalog.PackagesPs3)
                {
                    if (package != null && string.Equals(package.Url, item.Url, StringComparison.Ordinal))
                    {
                        if (string.IsNullOrEmpty(fileName))
                        {
                            fileName = package.Name;
                        }

                        isPackageRow = true;
                        break;
                    }
                }
            }

            // The old grid marked a download whose file was gone: "{name} ({FILE_MISSING})" with en_US "File Missing" (MainWindow.cs:2262-2272).
            if (!string.IsNullOrEmpty(item.FilePath) && !File.Exists(item.FilePath) && !Directory.Exists(item.FilePath))
            {
                fileName = MarkMissing(fileName);
            }

            return new DownloadRowInfo
            {
                Key = item.Platform + "|" + item.CategoryId + "|" + item.ModId + "|" + item.FilePath,
                ModId = item.ModId,
                PlatformText = AdapterMap.PlatformName(item.Platform),
                CategoryId = item.CategoryId,
                CategoryTitle = catalog.CategoryTitle(item.CategoryId),
                FileName = fileName,
                FilePath = item.FilePath,
                ModType = modType,
                Region = RegionText(isPackageRow, region),
                Version = version,
                DateTime = item.DateTime,
                Tag = item
            };
        }

        /// <summary>
        /// Deletes the downloaded archive and forgets the record. The record stays when the file cannot be deleted,
        /// so the list does not lie about what is on disk. A file that is already gone is not an error.
        /// </summary>
        public void DeleteDownload(DownloadRowInfo row)
        {
            if (row == null)
            {
                return;
            }

            // Write path: refuse when no settings are loaded. The UI shows the message; nothing is deleted.
            SettingsData settings = _context.Settings;
            if (settings == null)
            {
                throw new InvalidOperationException("Settings are not loaded yet. Nothing was deleted.");
            }

            DownloadedItem item = row.Tag as DownloadedItem;

            if (item == null && settings.DownloadedMods != null)
            {
                item = settings.DownloadedMods.Find(delegate (DownloadedItem x)
                {
                    return x != null && x.ModId == row.ModId
                        && AdapterMap.Same(x.CategoryId, row.CategoryId)
                        && string.Equals(x.FilePath, row.FilePath, StringComparison.Ordinal);
                });
            }

            string path = item != null ? item.FilePath : row.FilePath;
            bool deleteFile = false;
            bool deleteFolder = false;

            if (!string.IsNullOrEmpty(path))
            {
                // D-107: a file must lie inside the downloads folder and a folder must pass IsSafeToDeleteDirectory. A refusal
                // throws before anything is removed, and the list entry is kept.
                if (string.IsNullOrEmpty(settings.PathDownloads))
                {
                    throw new InvalidOperationException("The downloads folder is not set. Nothing was deleted.");
                }

                string downloadsRoot = settings.PathDownloads.GetFullPath(settings.PathAppData);

                if (File.Exists(path))
                {
                    SafePath.EnsureUnderRoot(downloadsRoot, path);
                    deleteFile = true;
                }
                else if (Directory.Exists(path))
                {
                    if (!SafePath.IsSafeToDeleteDirectory(downloadsRoot, path))
                    {
                        throw new InvalidOperationException("The folder is not inside the downloads folder, so it was not deleted.");
                    }

                    deleteFolder = true;
                }
            }

            // The record is removed and saved BEFORE anything on disk is deleted. If the save fails, nothing has been deleted and
            // the record is still there. (The old order deleted first, so a failed save left a record that pointed at a deleted file.)
            if (item != null && settings.DownloadedMods != null)
            {
                settings.DownloadedMods.Remove(item);
            }

            _context.Save();

            if (deleteFile)
            {
                File.Delete(path);
            }
            else if (deleteFolder)
            {
                Directory.Delete(path, true);
            }
        }
    }
}

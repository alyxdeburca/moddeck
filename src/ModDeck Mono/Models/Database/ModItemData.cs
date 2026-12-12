using ArisenStudio.Extensions;
using ArisenStudio.Io;
using ArisenStudio.Models.Resources;
using ArisenStudio.Runtime;
using ArisenStudio.Services.Extra;
using Humanizer;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Threading.Tasks;

namespace ArisenStudio.Models.Database
{
    public class ModItemData
    {
        public string Platform { get; set; }

        public int Id { get; set; }

        public string CategoryId { get; set; }

        public string Name { get; set; }

        public string FirmwareType { get; set; } = "n/a";

        public string Region { get; set; } = "n/a";

        public string CreatedBy { get; set; } = "Unknown";

        public string SubmittedBy { get; set; }

        public string Version { get; set; }

        public string GameMode { get; set; }

        public string ModType { get; set; }

        public string Description { get; set; }

        public List<DownloadFiles> DownloadFiles { get; set; }

        public Platform GetPlatform()
        {
            // Text that PlatformText does not know stays PS3, as the old switch expression did (old ModItemData.GetPlatform).
            // Case variants and the long names now reach their own platform instead of PS3.
            return PlatformText.Parse(Platform) ?? ArisenStudio.Platform.PS3;
        }

        public IEnumerable<string> Creators => CreatedBy.Split(new char[] { '/', '&' }).Select(x => x.Trim());

        public List<string> FirmwareTypes => FirmwareType.Split('/').ToList();

        public IEnumerable<string> ModTypes => ModType.Split(new char[] { '/', '&' }).Select(x => x.Trim());

        public IEnumerable<string> Versions
        {
            get
            {
                if (string.IsNullOrEmpty(Version)) return new List<string> { "-" };
                return Version.Split('/').Select(version => version.Trim()).ToList();
            }
        }

        public bool IsAnyRegion => Region.Equals("ALL") || Region.Equals("-");

        public IEnumerable<string> Regions
        {
            get
            {
                return Region.Split('/').Select(region =>
                {
                    switch (region)
                    {
                        case "ALL":
                            return "All Regions";
                        case "-":
                            return "n/a";
                        default:
                            return region;
                    }
                }).ToList();
            }
        }

        public IEnumerable<string> GameModes
        {
            get
            {
                return GameMode.Split('/').Select(mode =>
                {
                    switch (mode)
                    {
                        case "ALL":
                            return "All Game Modes";
                        case "MP":
                            return "Multiplayer";
                        case "ZM":
                            return "Zombies";
                        case "SP":
                            return "Singleplayer";
                        case "CO OP":
                            return "Co-Operative";
                        case "SPEC OPS":
                            return "Special Ops";
                        case "EXT":
                            return "Extinction";
                        default:
                            return "n/a";
                    }
                }).ToList();
            }
        }

        public string GetVersion(DownloadFiles downloadFiles)
        {
            return string.IsNullOrEmpty(downloadFiles.Version) ? string.Empty : $"-{downloadFiles.Version}";
        }

        public CategoryItem GetCategory(CategoriesData categoriesData)
        {
            return categoriesData.Categories.FirstOrDefault(x => x.Id.EqualsIgnoreCase(CategoryId)) ?? new CategoryItem { Title = "<Can't Find Name>" };
        }

        public CategoryType GetCategoryType(CategoriesData categoriesData)
        {
            return categoriesData.Categories.FirstOrDefault(x => x.Id.EqualsIgnoreCase(CategoryId))?.CategoryType ?? CategoryType.Game;
        }

        public string GetCategoryName(CategoriesData categoriesData)
        {
            return categoriesData.Categories.FirstOrDefault(x => x.Id.EqualsIgnoreCase(CategoryId))?.Title ?? "<Can't Find Name>";
        }

        /// <summary>
        /// Get the directory for extracting modded files.
        /// </summary>
        /// <returns> </returns>
        public string DownloadDataDirectory(DownloadFiles downloadFiles, CategoryItem category)
        {
            return SafePath.ChildPath(AppHost.Settings.PathDownloads.GetFullPath(AppHost.Settings.PathAppData), GetPlatform().Humanize(), SafePath.CleanSegment(category.CategoryType.Humanize()), SafePath.CleanSegment(category.Title), SafePath.CleanSegment(Name), $"{SafePath.CleanSegment(downloadFiles.Name)}{SafePath.CleanSegment(GetVersion(downloadFiles))}-{Id}") + Path.DirectorySeparatorChar;
        }

        /// <summary>
        /// Get the downloaded mods archive file path.
        /// </summary>
        /// <returns> Mods Archive File Path </returns>
        public string ArchiveZipFile(DownloadFiles downloadFiles, CategoryItem category)
        {
            return SafePath.ChildPath(AppHost.Settings.PathDownloads.GetFullPath(AppHost.Settings.PathAppData), GetPlatform().Humanize(), SafePath.CleanSegment(category.CategoryType.Humanize()), SafePath.CleanSegment(category.Title), SafePath.CleanSegment(Name), $"{SafePath.CleanSegment(downloadFiles.Name)}{SafePath.CleanSegment(GetVersion(downloadFiles))}-{Id}") + ".zip";
        }

        /// <summary>
        /// Download the modded files archive and extracts all files to <see cref="DownloadDataDirectory" />.
        /// </summary>
        /// <param name="downloadFiles"> </param>
        public async Task DownloadArchiveFiles(DownloadFiles downloadFiles, CategoryItem category, IProgress<int> progress = null)
        {
            string archivePath = DownloadDataDirectory(downloadFiles, category);
            string archiveFilePath = ArchiveZipFile(downloadFiles, category);

            if (Directory.Exists(archivePath))
            {
                // Only a folder strictly inside the downloads folder may be deleted (see SafePath.IsSafeToDeleteDirectory).
                if (!SafePath.IsSafeToDeleteDirectory(AppHost.Settings.PathDownloads.GetFullPath(AppHost.Settings.PathAppData), archivePath))
                {
                    throw new InvalidOperationException("The folder is not inside the downloads folder, so it was not deleted.");
                }

                try
                {
                    Directory.Delete(archivePath, true);
                }
                catch (Exception) { }
            }

            if (!Directory.Exists(archivePath))
            {
                Directory.CreateDirectory(archivePath);
            }

            if (File.Exists(archiveFilePath))
            {
                SafePath.EnsureUnderRoot(AppHost.Settings.PathDownloads.GetFullPath(AppHost.Settings.PathAppData), archiveFilePath);
                File.Delete(archiveFilePath);
            }

            // WebClient runs on HttpWebRequest: install the strict process-wide callback here, do not rely on Main having run first.
            ArisenStudio.Extensions.HttpExtensions.EnsureStrictTlsPolicy();
            using (WebClient webClient = new WebClient())
            {
                webClient.Headers.Add("Accept: application/zip");
                webClient.Headers.Add("User-Agent: Mozilla/5.0 (compatible; MSIE 9.0; Windows NT 6.1; WOW64; Trident/5.0)");

                webClient.DownloadProgressChanged += (sender, e) =>
                {
                    // Report download progress (0-100)
                    if (progress != null)
                    {
                        progress.Report(e.ProgressPercentage);
                    }
                };

                await webClient.DownloadFileTaskAsync(new Uri(downloadFiles.Url), archiveFilePath);
            }

            // Extract the archive file to the archive path
            SafePath.ExtractArchive(archiveFilePath, archivePath);

            DownloadedItem downloadItem = AppHost.Settings.DownloadedMods.FirstOrDefault(x => x.Platform == GetPlatform() && x.ModId == Id);

            if (downloadItem == null)
            {
                AppHost.Settings.DownloadedMods.Add(
                    new DownloadedItem()
                    {
                        Platform = GetPlatform(),
                        ModId = Id,
                        CategoryId = CategoryId,
                        DownloadFile = downloadFiles,
                        FilePath = archiveFilePath,
                        DateTime = DateTime.Now
                    });
            }
            else
            {
                AppHost.Settings.DownloadedMods[AppHost.Settings.DownloadedMods.IndexOf(downloadItem)] =
                    new DownloadedItem()
                    {
                        Platform = GetPlatform(),
                        ModId = Id,
                        CategoryId = CategoryId,
                        DownloadFile = downloadFiles,
                        FilePath = archiveFilePath,
                        DateTime = DateTime.Now
                    };
            }
        }
    }
}

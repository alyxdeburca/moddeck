using ArisenStudio.Extensions;
using ArisenStudio.Io;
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
    /// <summary>
    /// Get the game save information.
    /// </summary>
    public class GameSaveItemData
    {
        public string Platform { get; set; }

        public int Id { get; set; }

        public string CategoryId { get; set; }

        public string Name { get; set; }

        public string Region { get; set; }

        public DateTime LastUpdated { get; set; }

        public string CreatedBy { get; set; }

        public string SubmittedBy { get; set; }

        public string Version { get; set; }

        public string GameMode { get; set; }

        public string Description { get; set; }

        public List<DownloadFiles> DownloadFiles { get; set; }

        public IEnumerable<string> Creators => CreatedBy.Split(new char[] { '/', '&' }).Select(x => x.Trim());

        public Platform GetPlatform()
        {
            // Text that PlatformText does not know stays PS3, as the old switch did. Case variants and the long names
            // now reach their own platform instead of PS3.
            return PlatformText.Parse(Platform) ?? ArisenStudio.Platform.PS3;
        }

        /// <summary>
        /// Get the directory for extracting modded files.
        /// </summary>
        /// <returns> </returns>
        public string DownloadDataDirectory(DownloadFiles downloadFiles, CategoryItem category)
        {
            return SafePath.ChildPath(AppHost.Settings.PathDownloads.GetFullPath(AppHost.Settings.PathAppData), Platform.Humanize(), "Game Saves", SafePath.CleanSegment(category.Title), SafePath.CleanSegment(Name), SafePath.CleanSegment(CreatedBy), $"{SafePath.CleanSegment(downloadFiles.Name)}-{Version}-{Id}") + Path.DirectorySeparatorChar;
        }

        /// <summary>
        /// Get the downloaded mods archive file path.
        /// </summary>
        /// <returns> Mods Archive File Path </returns>
        public string ArchiveZipFile(DownloadFiles downloadFiles, CategoryItem category)
        {
            return SafePath.ChildPath(AppHost.Settings.PathDownloads.GetFullPath(AppHost.Settings.PathAppData), Platform.Humanize(), "Game Saves", SafePath.CleanSegment(category.Title), SafePath.CleanSegment(Name), SafePath.CleanSegment(CreatedBy), $"{SafePath.CleanSegment(downloadFiles.Name)}-{Version}-{Id}") + ".zip";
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

            SafePath.ExtractArchive(archiveFilePath, archivePath);
        }
    }
}

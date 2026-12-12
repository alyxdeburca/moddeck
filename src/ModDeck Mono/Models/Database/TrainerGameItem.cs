using ArisenStudio.Database;
using ArisenStudio.Extensions;
using ArisenStudio.Io;
using ArisenStudio.Runtime;
using Humanizer;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Threading.Tasks;

namespace ArisenStudio.Models.Database
{
    /// <summary>
    /// Get the game trainer information.
    /// </summary>
    public class TrainerGameItem
    {
        public string TitleId { get; set; }

        public string Description { get; set; }

        public List<TrainerItem> Trainers { get; set; }

        public Platform GetPlatform()
        {
            return Platform.XBOX360;
        }

        /// <summary>
        /// Get the directory for extracting the files.
        /// </summary>
        /// <returns> </returns>
        public string DownloadDataDirectory(TrainerItem trainerData)
        {
            string titleId = TitleId.RemoveInvalidChars();
            if (string.IsNullOrWhiteSpace(titleId))
            {
                throw new ArgumentNullException("TitleId", "Title ID is null, empty or whitespace after removing invalid characters.");
            }

            string trainerName = trainerData.Name.RemoveInvalidChars();
            if (string.IsNullOrWhiteSpace(trainerName))
            {
                throw new ArgumentNullException("trainerData.Name", "Trainer name is null, empty or whitespace after removing invalid characters.");
            }

            return SafePath.ChildPath(AppHost.Settings.PathDownloads.GetFullPath(AppHost.Settings.PathAppData), GetPlatform().Humanize(), "Trainers", titleId, trainerName) + Path.DirectorySeparatorChar;
        }

        /// <summary>
        /// Get the downloaded archive file path.
        /// </summary>
        /// <returns> Archive File Path </returns>
        public string ArchiveZipFile(TrainerItem trainerData)
        {
            string titleId = TitleId.RemoveInvalidChars();
            if (string.IsNullOrWhiteSpace(titleId))
            {
                throw new ArgumentNullException("TitleId", "Title ID is null, empty or whitespace after removing invalid characters.");
            }

            string trainerName = trainerData.Name.RemoveInvalidChars();
            if (string.IsNullOrWhiteSpace(trainerName))
            {
                throw new ArgumentNullException("trainerData.Name", "Trainer name is null, empty or whitespace after removing invalid characters.");
            }

            return SafePath.ChildPath(AppHost.Settings.PathDownloads.GetFullPath(AppHost.Settings.PathAppData), GetPlatform().Humanize(), "Trainers", titleId, $"{trainerName}.zip");
        }

        /// <summary>
        /// Download the archive and extracts all files to <see cref="DownloadDataDirectory" />.
        /// </summary>
        /// <param name="trainerData"> </param>
        public async Task DownloadArchiveFiles(TrainerItem trainerData, IProgress<int> progress = null)
        {
            string archivePath = DownloadDataDirectory(trainerData);
            string archiveFilePath = ArchiveZipFile(trainerData);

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
                // Only an archive inside this platform's Trainers folder may be deleted (see SafePath.EnsureUnderRoot).
                SafePath.EnsureUnderRoot(Path.Combine(AppHost.Settings.PathDownloads.GetFullPath(AppHost.Settings.PathAppData), GetPlatform().Humanize(), "Trainers"), archiveFilePath);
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
                    progress?.Report(e.ProgressPercentage);
                };

                await webClient.DownloadFileTaskAsync(new Uri(trainerData.Url), archiveFilePath);
            }

            // Extract the archive file to the archive path
            SafePath.ExtractArchive(archiveFilePath, archivePath);
        }
    }
}

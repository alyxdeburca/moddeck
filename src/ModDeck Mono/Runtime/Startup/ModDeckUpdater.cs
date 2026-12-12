using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ArisenStudio.Constants;
using ArisenStudio.Extensions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ArisenStudio.Runtime.Startup
{
    /// <summary>
    /// Parsed ModDeck release metadata from GitHub Releases API.
    /// </summary>
    public sealed class ModDeckReleaseInfo
    {
        public string TagName { get; set; }
        public string Version { get; set; }
        public string Name { get; set; }
        public string Body { get; set; }
        public string HtmlUrl { get; set; }
        public DateTimeOffset? PublishedAt { get; set; }
        public string AssetName { get; set; }
        public string AssetDownloadUrl { get; set; }
        public long AssetSize { get; set; }
        public string AssetSha256 { get; set; }
        public string ChecksumsAssetUrl { get; set; }
    }

    /// <summary>
    /// Result of checking GitHub Releases for a newer ModDeck version.
    /// </summary>
    public sealed class ModDeckUpdateCheckResult
    {
        public bool UpdateAvailable { get; set; }
        public string RunningVersion { get; set; }
        public ModDeckReleaseInfo Release { get; set; }
        public string Error { get; set; }
    }

    /// <summary>
    /// Progress snapshot emitted while downloading, verifying, and staging an update.
    /// </summary>
    public sealed class ModDeckUpdateProgress
    {
        public string Stage { get; set; }
        public long BytesReceived { get; set; }
        public long TotalBytes { get; set; }

        public int Percent
        {
            get
            {
                if (TotalBytes <= 0)
                {
                    return 0;
                }
                long pct = (BytesReceived * 100L) / TotalBytes;
                if (pct < 0) return 0;
                if (pct > 100) return 100;
                return (int)pct;
            }
        }
    }

    /// <summary>
    /// GitHub Releases auto-updater for ModDeck on Linux/Mono.
    /// Checks <see cref="Urls.ModDeckLatestReleaseApi" />, verifies SHA-256 checksums, safely stages and validates
    /// the zip archive (zip-slip guarded), then spawns a detached POSIX shell helper that waits for this process
    /// to exit, swaps the install directory contents, and relaunches ModDeck.
    /// </summary>
    public static class ModDeckUpdater
    {
        public const string UserAgent = "ModDeck-Updater";
        public const int MaxApiBytes = 256 * 1024;
        public const int MaxChecksumsBytes = 64 * 1024;
        public const long MaxArchiveBytes = 128L * 1024L * 1024L;
        public const long MaxExtractedBytes = 256L * 1024L * 1024L;
        public const int MaxArchiveEntries = 500;
        public const int MaxRedirects = 5;

        public static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(10);
        public static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(5);

        private static readonly object LatestLock = new object();
        private static ModDeckReleaseInfo _latestRelease;

        /// <summary>Most recently discovered newer ModDeck release, if any.</summary>
        public static ModDeckReleaseInfo LatestRelease
        {
            get
            {
                lock (LatestLock)
                {
                    return _latestRelease;
                }
            }
            internal set
            {
                lock (LatestLock)
                {
                    _latestRelease = value;
                }
            }
        }

        /// <summary>
        /// Directory containing the running <c>ArisenStudioMono.exe</c>.
        /// </summary>
        public static string GetInstallDirectory()
        {
            string location = Assembly.GetExecutingAssembly().Location;
            if (!string.IsNullOrEmpty(location))
            {
                return Path.GetDirectoryName(location);
            }
            return AppDomain.CurrentDomain.BaseDirectory;
        }

        /// <summary>
        /// Strips a leading 'v'/'V' and whitespace from a release tag (e.g. "v0.2.0" -> "0.2.0"). Pure.
        /// </summary>
        public static string NormalizeVersionTag(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag))
            {
                return null;
            }

            string trimmed = tag.Trim();
            if (trimmed.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed.Substring(1).Trim();
            }

            return trimmed.Length > 0 ? trimmed : null;
        }

        /// <summary>
        /// Allowlist of HTTPS hosts permitted for GitHub Releases API and asset downloads (including redirects). Pure.
        /// </summary>
        public static bool IsAllowedDownloadUri(Uri uri)
        {
            if (uri == null || !uri.IsAbsoluteUri || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string host = uri.Host ?? string.Empty;
            if (string.Equals(host, "api.github.com", StringComparison.OrdinalIgnoreCase)
                || string.Equals(host, "github.com", StringComparison.OrdinalIgnoreCase)
                || string.Equals(host, "objects.githubusercontent.com", StringComparison.OrdinalIgnoreCase)
                || string.Equals(host, "release-assets.githubusercontent.com", StringComparison.OrdinalIgnoreCase)
                || string.Equals(host, "codeload.github.com", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Parses a GitHub <c>/releases/latest</c> JSON object into <see cref="ModDeckReleaseInfo" />. Pure.
        /// </summary>
        public static ModDeckReleaseInfo ParseLatestReleaseJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            JObject root;
            try
            {
                root = JObject.Parse(json);
            }
            catch (JsonException)
            {
                return null;
            }

            if (root.Value<bool?>("draft") == true)
            {
                return null;
            }

            string tagName = root.Value<string>("tag_name");
            string version = NormalizeVersionTag(tagName);
            if (string.IsNullOrEmpty(version) || UpdateVersion.Compare("0.0.0", version) == VersionRelation.Invalid)
            {
                return null;
            }

            ModDeckReleaseInfo info = new ModDeckReleaseInfo
            {
                TagName = tagName,
                Version = version,
                Name = root.Value<string>("name") ?? tagName,
                Body = root.Value<string>("body") ?? string.Empty,
                HtmlUrl = root.Value<string>("html_url") ?? Urls.ModDeckReleasesPage
            };

            string publishedRaw = root.Value<string>("published_at");
            DateTimeOffset published;
            if (!string.IsNullOrEmpty(publishedRaw) && DateTimeOffset.TryParse(publishedRaw, out published))
            {
                info.PublishedAt = published;
            }

            JArray assets = root["assets"] as JArray;
            if (assets != null)
            {
                JObject bestZip = null;
                foreach (JToken token in assets)
                {
                    JObject asset = token as JObject;
                    if (asset == null)
                    {
                        continue;
                    }

                    string name = asset.Value<string>("name") ?? string.Empty;
                    string url = asset.Value<string>("browser_download_url") ?? string.Empty;
                    if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(url))
                    {
                        continue;
                    }

                    if (string.Equals(name, "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                    {
                        info.ChecksumsAssetUrl = url;
                        continue;
                    }

                    if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        if (bestZip == null || name.IndexOf("linux-mono", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            bestZip = asset;
                        }
                    }
                }

                if (bestZip != null)
                {
                    info.AssetName = bestZip.Value<string>("name");
                    info.AssetDownloadUrl = bestZip.Value<string>("browser_download_url");
                    info.AssetSize = bestZip.Value<long?>("size") ?? 0;

                    string digest = bestZip.Value<string>("digest");
                    if (!string.IsNullOrEmpty(digest) && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                    {
                        string hex = digest.Substring("sha256:".Length).Trim().ToLowerInvariant();
                        if (IsValidSha256Hex(hex))
                        {
                            info.AssetSha256 = hex;
                        }
                    }
                }
            }

            return info;
        }

        /// <summary>
        /// Parses a standard <c>sha256sum</c> file and returns the lowercase 64-char SHA-256 hex for <paramref name="assetName" />. Pure.
        /// </summary>
        public static string ParseSha256Sums(string text, string assetName)
        {
            if (string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(assetName))
            {
                return null;
            }

            string[] lines = text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string rawLine in lines)
            {
                string line = rawLine.Trim();
                if (line.Length < 66 || line.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }

                int space = line.IndexOfAny(new char[] { ' ', '\t' });
                if (space != 64)
                {
                    continue;
                }

                string hex = line.Substring(0, 64).ToLowerInvariant();
                if (!IsValidSha256Hex(hex))
                {
                    continue;
                }

                string file = line.Substring(space).Trim().TrimStart('*');
                if (file.StartsWith("./", StringComparison.Ordinal))
                {
                    file = file.Substring(2);
                }

                if (string.Equals(file, assetName, StringComparison.OrdinalIgnoreCase))
                {
                    return hex;
                }
            }

            return null;
        }

        /// <summary>True when <paramref name="hex" /> is a 64-character hexadecimal string. Pure.</summary>
        public static bool IsValidSha256Hex(string hex)
        {
            if (string.IsNullOrEmpty(hex) || hex.Length != 64)
            {
                return false;
            }

            for (int i = 0; i < hex.Length; i++)
            {
                char c = hex[i];
                bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!ok)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Computes the lowercase SHA-256 hex digest of a file on disk.
        /// </summary>
        public static string ComputeSha256Hex(string filePath)
        {
            using (FileStream stream = File.OpenRead(filePath))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(stream);
                StringBuilder sb = new StringBuilder(64);
                for (int i = 0; i < hash.Length; i++)
                {
                    sb.Append(hash[i].ToString("x2"));
                }
                return sb.ToString();
            }
        }

        /// <summary>
        /// Checks GitHub Releases for a newer ModDeck version. Never throws.
        /// </summary>
        public static async Task<ModDeckUpdateCheckResult> CheckForUpdateAsync(string runningVersion, CancellationToken cancellationToken)
        {
            ModDeckUpdateCheckResult result = new ModDeckUpdateCheckResult
            {
                RunningVersion = runningVersion
            };

            try
            {
                Uri apiUri;
                if (!Uri.TryCreate(Urls.ModDeckLatestReleaseApi, UriKind.Absolute, out apiUri) || !IsAllowedDownloadUri(apiUri))
                {
                    result.Error = "The ModDeck update API URL is invalid.";
                    return result;
                }

                byte[] body = await DownloadBytesCappedAsync(apiUri, MaxApiBytes, CheckTimeout, cancellationToken).ConfigureAwait(false);
                string json = Encoding.UTF8.GetString(body);
                ModDeckReleaseInfo release = ParseLatestReleaseJson(json);
                if (release == null)
                {
                    result.Error = "Unable to parse the latest ModDeck release information.";
                    return result;
                }

                result.Release = release;
                VersionRelation relation = UpdateVersion.Compare(runningVersion, release.Version);
                if (relation == VersionRelation.Newer)
                {
                    result.UpdateAvailable = true;
                    LatestRelease = release;
                }
                else
                {
                    result.UpdateAvailable = false;
                }
                return result;
            }
            catch (OperationCanceledException)
            {
                result.Error = "Update check was cancelled.";
                return result;
            }
            catch (Exception ex)
            {
                result.Error = "Unable to check for ModDeck updates: " + ex.Message;
                return result;
            }
        }

        /// <summary>
        /// Returns true when the current user has write permission in <paramref name="installDir" />.
        /// </summary>
        public static bool CanWriteInstallDirectory(string installDir)
        {
            if (string.IsNullOrWhiteSpace(installDir) || !Directory.Exists(installDir))
            {
                return false;
            }

            string probe = Path.Combine(installDir, ".moddeck-write-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return true;
            }
            catch
            {
                try
                {
                    if (File.Exists(probe))
                    {
                        File.Delete(probe);
                    }
                }
                catch
                {
                    // Ignore cleanup error.
                }
                return false;
            }
        }

        /// <summary>
        /// Safely extracts a ModDeck release zip into <paramref name="payloadDir" />, flattening a single top-level folder
        /// if present, enforcing zip-slip/size/count limits, verifying <c>ArisenStudioMono.exe</c> (MZ header), and ensuring
        /// the <c>moddeck</c> launcher script resolves symlinks via <c>readlink -f</c>.
        /// </summary>
        public static void ExtractAndStageZip(string zipPath, string payloadDir)
        {
            if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath))
            {
                throw new FileNotFoundException("Update archive not found.", zipPath);
            }

            string rawDir = Path.Combine(Path.GetDirectoryName(payloadDir) ?? Path.GetTempPath(), "raw-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(rawDir);
            string fullRawRoot = Path.GetFullPath(rawDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

            try
            {
                using (ZipArchive archive = ZipFile.OpenRead(zipPath))
                {
                    if (archive.Entries.Count == 0)
                    {
                        throw new InvalidDataException("The update archive is empty.");
                    }
                    if (archive.Entries.Count > MaxArchiveEntries)
                    {
                        throw new InvalidDataException("The update archive contains too many entries.");
                    }

                    long totalExtracted = 0;
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        string entryName = (entry.FullName ?? string.Empty).Replace('\\', '/');
                        if (string.IsNullOrEmpty(entryName) || entryName.StartsWith("/", StringComparison.Ordinal))
                        {
                            throw new InvalidDataException("Unsafe entry path in update archive: " + entryName);
                        }

                        string destPath = Path.GetFullPath(Path.Combine(rawDir, entryName));
                        if (!destPath.StartsWith(fullRawRoot, StringComparison.Ordinal))
                        {
                            throw new InvalidDataException("Archive entry escapes staging directory: " + entryName);
                        }

                        if (entryName.EndsWith("/", StringComparison.Ordinal))
                        {
                            Directory.CreateDirectory(destPath);
                            continue;
                        }

                        string parent = Path.GetDirectoryName(destPath);
                        if (!string.IsNullOrEmpty(parent))
                        {
                            Directory.CreateDirectory(parent);
                        }

                        using (Stream input = entry.Open())
                        using (FileStream output = File.Create(destPath))
                        {
                            byte[] buffer = new byte[16384];
                            int read;
                            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                totalExtracted += read;
                                if (totalExtracted > MaxExtractedBytes)
                                {
                                    throw new InvalidDataException("The extracted update exceeds the size limit.");
                                }
                                output.Write(buffer, 0, read);
                            }
                        }
                    }
                }

                // Flatten single top-level directory (e.g. moddeck-0.2.0-linux-mono/).
                string sourceRoot = rawDir;
                string[] topFiles = Directory.GetFiles(rawDir);
                string[] topDirs = Directory.GetDirectories(rawDir);
                if (topFiles.Length == 0 && topDirs.Length == 1)
                {
                    sourceRoot = topDirs[0];
                }

                string exeCandidate = Path.Combine(sourceRoot, "ArisenStudioMono.exe");
                if (!File.Exists(exeCandidate))
                {
                    throw new InvalidDataException("The update archive does not contain ArisenStudioMono.exe.");
                }

                byte[] header = new byte[2];
                using (FileStream fs = File.OpenRead(exeCandidate))
                {
                    if (fs.Read(header, 0, 2) != 2 || header[0] != (byte)'M' || header[1] != (byte)'Z')
                    {
                        throw new InvalidDataException("ArisenStudioMono.exe in the update archive is not a valid executable.");
                    }
                }

                // Ensure the launcher script resolves symlinks so ~/.local/bin/moddeck stays working.
                string launcherCandidate = Path.Combine(sourceRoot, "moddeck");
                if (File.Exists(launcherCandidate))
                {
                    string scriptText = File.ReadAllText(launcherCandidate);
                    const string oldDirLine = "DIR=\"$(cd \"$(dirname \"${BASH_SOURCE[0]}\")\" && pwd)\"";
                    const string fixedDirLine = "DIR=\"$(cd \"$(dirname \"$(readlink -f \"${BASH_SOURCE[0]}\")\")\" && pwd)\"";
                    if (scriptText.Contains(oldDirLine))
                    {
                        File.WriteAllText(launcherCandidate, scriptText.Replace(oldDirLine, fixedDirLine), new UTF8Encoding(false));
                    }
                }

                if (Directory.Exists(payloadDir))
                {
                    Directory.Delete(payloadDir, true);
                }

                if (string.Equals(sourceRoot, rawDir, StringComparison.Ordinal))
                {
                    Directory.Move(rawDir, payloadDir);
                }
                else
                {
                    Directory.Move(sourceRoot, payloadDir);
                    Directory.Delete(rawDir, true);
                }
            }
            catch
            {
                try
                {
                    if (Directory.Exists(rawDir))
                    {
                        Directory.Delete(rawDir, true);
                    }
                }
                catch
                {
                    // Best-effort cleanup.
                }
                throw;
            }
        }

        /// <summary>
        /// Escapes a string for safe inclusion inside single quotes in POSIX sh. Pure.
        /// </summary>
        public static string ShellQuote(string value)
        {
            return "'" + (value ?? string.Empty).Replace("'", "'\\''") + "'";
        }

        /// <summary>
        /// Builds a POSIX sh helper script that waits for <paramref name="parentPid" /> to exit, copies staged files
        /// into <paramref name="installDir" />, removes <paramref name="stagingRoot" />, and relaunches ModDeck. Pure.
        /// </summary>
        public static string BuildSwapAndRelaunchScript(int parentPid, string stagingRoot, string payloadDir, string installDir)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("#!/bin/sh\n");
            sb.Append("set -eu\n");
            sb.Append("OLD_PID=").Append(parentPid).Append("\n");
            sb.Append("STAGE_ROOT=").Append(ShellQuote(stagingRoot)).Append("\n");
            sb.Append("PAYLOAD_DIR=").Append(ShellQuote(payloadDir)).Append("\n");
            sb.Append("INSTALL_DIR=").Append(ShellQuote(installDir)).Append("\n");
            sb.Append("i=0\n");
            sb.Append("while kill -0 \"$OLD_PID\" 2>/dev/null && [ \"$i\" -lt 150 ]; do\n");
            sb.Append("  sleep 0.1\n");
            sb.Append("  i=$((i + 1))\n");
            sb.Append("done\n");
            sb.Append("cp -a \"$PAYLOAD_DIR\"/. \"$INSTALL_DIR\"/\n");
            sb.Append("if [ -f \"$INSTALL_DIR/moddeck\" ]; then\n");
            sb.Append("  chmod +x \"$INSTALL_DIR/moddeck\"\n");
            sb.Append("fi\n");
            sb.Append("rm -rf \"$STAGE_ROOT\"\n");
            sb.Append("if [ -x \"$INSTALL_DIR/moddeck\" ]; then\n");
            sb.Append("  nohup \"$INSTALL_DIR/moddeck\" >/dev/null 2>&1 &\n");
            sb.Append("else\n");
            sb.Append("  nohup mono \"$INSTALL_DIR/ArisenStudioMono.exe\" >/dev/null 2>&1 &\n");
            sb.Append("fi\n");
            return sb.ToString();
        }

        /// <summary>
        /// Downloads the release archive, verifies SHA-256 checksum (if published via GitHub digest or SHA256SUMS.txt),
        /// stages and validates the files, and starts the detached swap-and-relaunch script.
        /// Returns once the helper process has started; caller should close the application immediately.
        /// </summary>
        public static async Task DownloadVerifyAndLaunchInstallerAsync(
            ModDeckReleaseInfo release,
            string installDir,
            IProgress<ModDeckUpdateProgress> progress,
            CancellationToken cancellationToken)
        {
            if (release == null)
            {
                throw new ArgumentNullException("release");
            }
            if (string.IsNullOrEmpty(release.AssetDownloadUrl))
            {
                throw new InvalidOperationException("This release does not include a downloadable Linux/Mono zip package.");
            }

            Uri assetUri;
            if (!Uri.TryCreate(release.AssetDownloadUrl, UriKind.Absolute, out assetUri) || !IsAllowedDownloadUri(assetUri))
            {
                throw new InvalidOperationException("The release asset URL is not an allowed HTTPS GitHub address.");
            }

            if (!CanWriteInstallDirectory(installDir))
            {
                throw new UnauthorizedAccessException("ModDeck cannot write to its install directory (" + installDir + "). Update manually from GitHub.");
            }

            string stageRoot = Path.Combine(Path.GetTempPath(), "moddeck-update-" + Guid.NewGuid().ToString("N"));
            string zipPath = Path.Combine(stageRoot, "update.zip");
            string payloadDir = Path.Combine(stageRoot, "payload");
            string scriptPath = Path.Combine(stageRoot, "apply-update.sh");
            Directory.CreateDirectory(stageRoot);

            bool handoffStarted = false;
            try
            {
                Report(progress, "Downloading " + (release.AssetName ?? "update archive") + "...", 0, release.AssetSize);
                await DownloadFileWithProgressAsync(assetUri, zipPath, release.AssetSize, progress, cancellationToken).ConfigureAwait(false);

                cancellationToken.ThrowIfCancellationRequested();
                Report(progress, "Verifying SHA-256 checksum...", 100, 100);
                string expectedSha = release.AssetSha256;
                if (string.IsNullOrEmpty(expectedSha) && !string.IsNullOrEmpty(release.ChecksumsAssetUrl))
                {
                    Uri sumsUri;
                    if (Uri.TryCreate(release.ChecksumsAssetUrl, UriKind.Absolute, out sumsUri) && IsAllowedDownloadUri(sumsUri))
                    {
                        byte[] sumsBytes = await DownloadBytesCappedAsync(sumsUri, MaxChecksumsBytes, CheckTimeout, cancellationToken).ConfigureAwait(false);
                        expectedSha = ParseSha256Sums(Encoding.UTF8.GetString(sumsBytes), release.AssetName);
                    }
                }

                if (!string.IsNullOrEmpty(expectedSha))
                {
                    string actualSha = ComputeSha256Hex(zipPath);
                    if (!string.Equals(actualSha, expectedSha, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidDataException("SHA-256 checksum mismatch for " + release.AssetName + ".");
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();
                Report(progress, "Extracting and validating update...", 100, 100);
                await Task.Run(() => ExtractAndStageZip(zipPath, payloadDir), cancellationToken).ConfigureAwait(false);

                Report(progress, "Installing update and restarting ModDeck...", 100, 100);
                int pid = Process.GetCurrentProcess().Id;
                string script = BuildSwapAndRelaunchScript(pid, stageRoot, payloadDir, installDir);
                File.WriteAllText(scriptPath, script, new UTF8Encoding(false));

                ProcessStartInfo psi = new ProcessStartInfo("/bin/sh", ShellQuote(scriptPath))
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = Path.GetTempPath()
                };
                Process started = Process.Start(psi);
                if (started == null)
                {
                    throw new InvalidOperationException("Could not start the update installer helper.");
                }
                handoffStarted = true;
            }
            finally
            {
                if (!handoffStarted)
                {
                    try
                    {
                        if (Directory.Exists(stageRoot))
                        {
                            Directory.Delete(stageRoot, true);
                        }
                    }
                    catch
                    {
                        // Best-effort cleanup.
                    }
                }
            }
        }

        private static void Report(IProgress<ModDeckUpdateProgress> progress, string stage, long received, long total)
        {
            if (progress != null)
            {
                progress.Report(new ModDeckUpdateProgress
                {
                    Stage = stage,
                    BytesReceived = received,
                    TotalBytes = total
                });
            }
        }

        private static async Task<HttpResponseMessage> SendWithAllowedRedirectsAsync(
            HttpClient client,
            Uri initialUri,
            CancellationToken cancellationToken)
        {
            Uri current = initialUri;
            for (int hop = 0; hop <= MaxRedirects; hop++)
            {
                if (!IsAllowedDownloadUri(current))
                {
                    throw new InvalidOperationException("Redirected to a disallowed host: " + current);
                }

                HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, current);
                req.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
                if (string.Equals(current.Host, "api.github.com", StringComparison.OrdinalIgnoreCase))
                {
                    req.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
                }

                HttpResponseMessage response = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
                int code = (int)response.StatusCode;
                if (code == 301 || code == 302 || code == 303 || code == 307 || code == 308)
                {
                    Uri location = response.Headers.Location;
                    response.Dispose();
                    if (location == null)
                    {
                        throw new InvalidOperationException("Server returned a redirect with no Location header.");
                    }
                    current = location.IsAbsoluteUri ? location : new Uri(current, location);
                    continue;
                }

                return response;
            }

            throw new InvalidOperationException("Too many redirects while downloading ModDeck update.");
        }

        private static async Task<byte[]> DownloadBytesCappedAsync(
            Uri uri,
            int maxBytes,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            using (CancellationTokenSource timer = new CancellationTokenSource(timeout))
            using (CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(timer.Token, cancellationToken))
            using (HttpClient client = HttpExtensions.CreateStrictHttpClient(timeout, allowAutoRedirect: false))
            using (HttpResponseMessage response = await SendWithAllowedRedirectsAsync(client, uri, linked.Token).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();

                long? declared = response.Content.Headers.ContentLength;
                if (declared.HasValue && declared.Value > maxBytes)
                {
                    throw new InvalidDataException("Response exceeds size limit.");
                }

                using (Stream stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (MemoryStream buffer = new MemoryStream())
                {
                    byte[] chunk = new byte[8192];
                    int read;
                    while ((read = await stream.ReadAsync(chunk, 0, chunk.Length, linked.Token).ConfigureAwait(false)) > 0)
                    {
                        if (buffer.Length + read > maxBytes)
                        {
                            throw new InvalidDataException("Response exceeds size limit.");
                        }
                        buffer.Write(chunk, 0, read);
                    }
                    return buffer.ToArray();
                }
            }
        }

        private static async Task DownloadFileWithProgressAsync(
            Uri uri,
            string destinationPath,
            long expectedSize,
            IProgress<ModDeckUpdateProgress> progress,
            CancellationToken cancellationToken)
        {
            using (CancellationTokenSource timer = new CancellationTokenSource(DownloadTimeout))
            using (CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(timer.Token, cancellationToken))
            using (HttpClient client = HttpExtensions.CreateStrictHttpClient(DownloadTimeout, allowAutoRedirect: false))
            using (HttpResponseMessage response = await SendWithAllowedRedirectsAsync(client, uri, linked.Token).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();

                long total = response.Content.Headers.ContentLength ?? expectedSize;
                if (total > MaxArchiveBytes)
                {
                    throw new InvalidDataException("The update archive exceeds the maximum allowed size.");
                }

                using (Stream input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (FileStream output = File.Create(destinationPath))
                {
                    byte[] buffer = new byte[16384];
                    long received = 0;
                    int read;
                    while ((read = await input.ReadAsync(buffer, 0, buffer.Length, linked.Token).ConfigureAwait(false)) > 0)
                    {
                        received += read;
                        if (received > MaxArchiveBytes)
                        {
                            throw new InvalidDataException("The update archive exceeds the maximum allowed size.");
                        }
                        await output.WriteAsync(buffer, 0, read, linked.Token).ConfigureAwait(false);
                        Report(progress, FormatDownloadStage(received, total), received, total > 0 ? total : received);
                    }
                }
            }
        }

        private static string FormatDownloadStage(long received, long total)
        {
            double recMb = received / (1024.0 * 1024.0);
            if (total > 0)
            {
                double totMb = total / (1024.0 * 1024.0);
                int pct = (int)Math.Min(100, (received * 100L) / total);
                return string.Format("Downloading update... {0}% ({1:0.0} / {2:0.0} MB)", pct, recMb, totMb);
            }
            return string.Format("Downloading update... ({0:0.0} MB)", recMb);
        }
    }
}

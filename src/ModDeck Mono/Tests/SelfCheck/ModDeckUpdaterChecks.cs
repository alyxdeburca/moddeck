#if SELFCHECK
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using ArisenStudio.Runtime.Startup;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Offline checks for the ModDeck GitHub Releases auto-updater: release JSON parsing, asset/checksum selection,
    /// HTTPS host allowlist, safe zip staging (flatten, MZ header, symlink launcher fix, zip-slip rejection),
    /// and POSIX swap-and-relaunch script generation. No network calls.
    /// </summary>
    internal static class ModDeckUpdaterChecks
    {
        private const string SampleReleaseJson =
            "{" +
            "\"tag_name\":\"v0.2.0\"," +
            "\"name\":\"ModDeck v0.2.0\"," +
            "\"body\":\"- Improved dashboard scaling\\n- Added auto-updater\"," +
            "\"html_url\":\"https://github.com/alyxdeburca/moddeck/releases/tag/v0.2.0\"," +
            "\"draft\":false," +
            "\"published_at\":\"2026-12-12T20:00:00Z\"," +
            "\"assets\":[" +
            "{\"name\":\"moddeck-0.2.0-linux-mono.tar.gz\",\"size\":1000,\"browser_download_url\":\"https://github.com/alyxdeburca/moddeck/releases/download/v0.2.0/moddeck-0.2.0-linux-mono.tar.gz\"}," +
            "{\"name\":\"moddeck-0.2.0-linux-mono.zip\",\"size\":2048,\"digest\":\"sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef\",\"browser_download_url\":\"https://github.com/alyxdeburca/moddeck/releases/download/v0.2.0/moddeck-0.2.0-linux-mono.zip\"}," +
            "{\"name\":\"SHA256SUMS.txt\",\"size\":120,\"browser_download_url\":\"https://github.com/alyxdeburca/moddeck/releases/download/v0.2.0/SHA256SUMS.txt\"}" +
            "]}";

        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("ModDeckUpdater.NormalizeVersionTag", CheckNormalizeVersionTag));
            cases.Add(new SelfCheckCase("ModDeckUpdater.AllowedDownloadUri", CheckAllowedDownloadUri));
            cases.Add(new SelfCheckCase("ModDeckUpdater.ParseLatestReleaseJson", CheckParseLatestReleaseJson));
            cases.Add(new SelfCheckCase("ModDeckUpdater.ParseSha256Sums", CheckParseSha256Sums));
            cases.Add(new SelfCheckCase("ModDeckUpdater.ExtractAndStageZip.ValidFlattened", CheckExtractAndStageValid));
            cases.Add(new SelfCheckCase("ModDeckUpdater.ExtractAndStageZip.RejectsZipSlip", CheckExtractRejectsZipSlip));
            cases.Add(new SelfCheckCase("ModDeckUpdater.ExtractAndStageZip.RejectsNonMzExe", CheckExtractRejectsNonMz));
            cases.Add(new SelfCheckCase("ModDeckUpdater.BuildSwapAndRelaunchScript", CheckBuildSwapScript));
        }

        private static void CheckNormalizeVersionTag()
        {
            SelfCheckAssert.Equal("0.2.0", ModDeckUpdater.NormalizeVersionTag("v0.2.0"), "lowercase v");
            SelfCheckAssert.Equal("1.2.3", ModDeckUpdater.NormalizeVersionTag(" V1.2.3 "), "uppercase V with spaces");
            SelfCheckAssert.Equal("0.1.0", ModDeckUpdater.NormalizeVersionTag("0.1.0"), "no prefix");
            SelfCheckAssert.True(ModDeckUpdater.NormalizeVersionTag("") == null, "empty tag");
            SelfCheckAssert.True(ModDeckUpdater.NormalizeVersionTag(null) == null, "null tag");
        }

        private static void CheckAllowedDownloadUri()
        {
            SelfCheckAssert.True(ModDeckUpdater.IsAllowedDownloadUri(new Uri("https://api.github.com/repos/alyxdeburca/moddeck/releases/latest")), "api.github.com");
            SelfCheckAssert.True(ModDeckUpdater.IsAllowedDownloadUri(new Uri("https://github.com/alyxdeburca/moddeck/releases/download/v0.2.0/moddeck.zip")), "github.com");
            SelfCheckAssert.True(ModDeckUpdater.IsAllowedDownloadUri(new Uri("https://objects.githubusercontent.com/github-production-release-asset/foo")), "objects.githubusercontent.com");
            SelfCheckAssert.True(ModDeckUpdater.IsAllowedDownloadUri(new Uri("https://release-assets.githubusercontent.com/foo")), "release-assets.githubusercontent.com");
            SelfCheckAssert.True(!ModDeckUpdater.IsAllowedDownloadUri(new Uri("http://github.com/alyxdeburca/moddeck")), "http refused");
            SelfCheckAssert.True(!ModDeckUpdater.IsAllowedDownloadUri(new Uri("https://evil.example/moddeck.zip")), "untrusted host refused");
            SelfCheckAssert.True(!ModDeckUpdater.IsAllowedDownloadUri(null), "null uri refused");
        }

        private static void CheckParseLatestReleaseJson()
        {
            ModDeckReleaseInfo info = ModDeckUpdater.ParseLatestReleaseJson(SampleReleaseJson);
            SelfCheckAssert.NotNull(info, "parsed release");
            SelfCheckAssert.Equal("v0.2.0", info.TagName, "tag name");
            SelfCheckAssert.Equal("0.2.0", info.Version, "normalized version");
            SelfCheckAssert.Equal("ModDeck v0.2.0", info.Name, "release name");
            SelfCheckAssert.Equal("moddeck-0.2.0-linux-mono.zip", info.AssetName, "selected linux-mono zip asset");
            SelfCheckAssert.Equal(2048L, info.AssetSize, "asset size");
            SelfCheckAssert.Equal("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", info.AssetSha256, "asset sha256 digest");
            SelfCheckAssert.True(info.ChecksumsAssetUrl != null && info.ChecksumsAssetUrl.EndsWith("SHA256SUMS.txt", StringComparison.Ordinal), "checksums asset url");
            SelfCheckAssert.Equal(VersionRelation.Newer, UpdateVersion.Compare("0.1.0.0", info.Version), "0.2.0 newer than 0.1.0.0");

            SelfCheckAssert.True(ModDeckUpdater.ParseLatestReleaseJson("{\"tag_name\":\"v0.2.0\",\"draft\":true}") == null, "draft release ignored");
            SelfCheckAssert.True(ModDeckUpdater.ParseLatestReleaseJson("not json") == null, "bad json ignored");
        }

        private static void CheckParseSha256Sums()
        {
            string sums =
                "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa  moddeck-0.2.0-linux-mono.tar.gz\n" +
                "BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB *./moddeck-0.2.0-linux-mono.zip\n";
            SelfCheckAssert.Equal(
                "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
                ModDeckUpdater.ParseSha256Sums(sums, "moddeck-0.2.0-linux-mono.zip"),
                "parsed sha256 for zip");
            SelfCheckAssert.True(ModDeckUpdater.ParseSha256Sums(sums, "missing.zip") == null, "missing file returns null");
        }

        private static void CheckExtractAndStageValid()
        {
            string root = Path.Combine(Path.GetTempPath(), "moddeck-updater-check-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string zipPath = Path.Combine(root, "release.zip");
                string payloadDir = Path.Combine(root, "payload");
                using (ZipArchive zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
                {
                    WriteZipEntry(zip, "moddeck-0.2.0-linux-mono/ArisenStudioMono.exe", new byte[] { (byte)'M', (byte)'Z', 0x90, 0x00 });
                    WriteZipEntry(zip, "moddeck-0.2.0-linux-mono/moddeck", Encoding.UTF8.GetBytes("#!/usr/bin/env bash\nDIR=\"$(cd \"$(dirname \"${BASH_SOURCE[0]}\")\" && pwd)\"\nexec mono \"$DIR/ArisenStudioMono.exe\" \"$@\"\n"));
                }

                ModDeckUpdater.ExtractAndStageZip(zipPath, payloadDir);

                SelfCheckAssert.True(File.Exists(Path.Combine(payloadDir, "ArisenStudioMono.exe")), "exe flattened to payload root");
                string launcher = File.ReadAllText(Path.Combine(payloadDir, "moddeck"));
                SelfCheckAssert.True(launcher.Contains("readlink -f"), "launcher updated to resolve symlinks");

                string sha = ModDeckUpdater.ComputeSha256Hex(zipPath);
                SelfCheckAssert.True(ModDeckUpdater.IsValidSha256Hex(sha), "computed sha256 is 64 hex chars");
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
        }

        private static void CheckExtractRejectsZipSlip()
        {
            string root = Path.Combine(Path.GetTempPath(), "moddeck-updater-slip-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string zipPath = Path.Combine(root, "evil.zip");
                string payloadDir = Path.Combine(root, "payload");
                using (ZipArchive zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
                {
                    WriteZipEntry(zip, "../escape.txt", Encoding.UTF8.GetBytes("bad"));
                }

                bool threw = false;
                try
                {
                    ModDeckUpdater.ExtractAndStageZip(zipPath, payloadDir);
                }
                catch (InvalidDataException)
                {
                    threw = true;
                }
                SelfCheckAssert.True(threw, "zip slip must throw InvalidDataException");
                SelfCheckAssert.True(!File.Exists(Path.Combine(root, "escape.txt")), "escaped file must not be written");
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
        }

        private static void CheckExtractRejectsNonMz()
        {
            string root = Path.Combine(Path.GetTempPath(), "moddeck-updater-mz-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string zipPath = Path.Combine(root, "bad-exe.zip");
                string payloadDir = Path.Combine(root, "payload");
                using (ZipArchive zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
                {
                    WriteZipEntry(zip, "ArisenStudioMono.exe", Encoding.UTF8.GetBytes("not an exe"));
                }

                bool threw = false;
                try
                {
                    ModDeckUpdater.ExtractAndStageZip(zipPath, payloadDir);
                }
                catch (InvalidDataException)
                {
                    threw = true;
                }
                SelfCheckAssert.True(threw, "non-MZ exe must throw InvalidDataException");
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
        }

        private static void CheckBuildSwapScript()
        {
            string script = ModDeckUpdater.BuildSwapAndRelaunchScript(4242, "/tmp/stage's dir", "/tmp/stage's dir/payload", "/home/alyx/.local/share/moddeck");
            SelfCheckAssert.True(script.Contains("OLD_PID=4242"), "contains parent pid");
            SelfCheckAssert.True(script.Contains("STAGE_ROOT='/tmp/stage'\\''s dir'"), "single quotes escaped safely");
            SelfCheckAssert.True(script.Contains("cp -a \"$PAYLOAD_DIR\"/. \"$INSTALL_DIR\"/"), "copies payload into install dir");
            SelfCheckAssert.True(script.Contains("chmod +x \"$INSTALL_DIR/moddeck\""), "marks launcher executable");
            SelfCheckAssert.True(script.Contains("nohup \"$INSTALL_DIR/moddeck\""), "relaunches launcher");
        }

        private static void WriteZipEntry(ZipArchive zip, string path, byte[] data)
        {
            ZipArchiveEntry entry = zip.CreateEntry(path);
            using (Stream s = entry.Open())
            {
                s.Write(data, 0, data.Length);
            }
        }
    }
}
#endif

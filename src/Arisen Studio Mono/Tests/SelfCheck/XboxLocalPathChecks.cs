#if SELFCHECK
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using ArisenStudio.Extensions;
using ArisenStudio.Forms.Tools;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Local-path checks for the Xbox 360 screenshot tool and the Xbox local files (feature X19, plan section 4.6 X39).
    /// Deterministic and offline: the screenshot helper is pure, the delete guard works on a temporary folder that the check
    /// removes again, and the source scan reads text files only. No console, no network, no window is shown.
    /// IntegrationChecks already covers UserFolders, IoExtensions.GetFullPath, TransferLocalPaths, SettingsData and the
    /// game-save items; these checks do not repeat that. They cover the screenshot folder and file name, the delete guard,
    /// and the Xbox form sources that build local paths (DashlaunchEditor and GameSaveResigner are instance-bound, so the
    /// source is read instead of the form being built).
    /// Registration: add <c>XboxLocalPathChecks.AddTo(cases);</c> to SelfCheckRunner.Run after <c>IntegrationChecks.AddTo</c>,
    /// and add <c>Tests\SelfCheck\XboxLocalPathChecks.cs</c> to the csproj.
    /// Not compiled or run when written (no Mono on the authoring host).
    /// SKIP convention: SelfCheckRunner reports SKIP (never PASS) when a missing source file throws a message starting
    /// with "SKIP:". Nothing here treats it as a pass.
    /// </summary>
    internal static class XboxLocalPathChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("XboxLocalPaths.ScreenshotFolder", ScreenshotFolder));
            cases.Add(new SelfCheckCase("XboxLocalPaths.ScreenshotDefaultName", ScreenshotDefaultName));
            cases.Add(new SelfCheckCase("XboxLocalPaths.ScreenshotTypedName", ScreenshotTypedName));
            cases.Add(new SelfCheckCase("XboxLocalPaths.ScreenshotNextFreePath", ScreenshotNextFreePath));
            cases.Add(new SelfCheckCase("XboxLocalPaths.DeleteGuard.AcceptsOwnFile", DeleteGuardAccepts));
            cases.Add(new SelfCheckCase("XboxLocalPaths.DeleteGuard.Refuses", DeleteGuardRefuses));
            cases.Add(new SelfCheckCase("XboxLocalPaths.SourceLocalLiterals", SourceLocalLiterals));
        }

        private static bool LinuxStyleSeparator()
        {
            return Path.DirectorySeparatorChar == '/';
        }

        private static void ScreenshotFolder()
        {
            string appData = Path.Combine("/home/sample", ".config", "ModDeck") + Path.DirectorySeparatorChar;
            string folder = ScreenshotFilePaths.FolderFor(appData, "Xbox");

            SelfCheckAssert.Equal(Path.Combine(appData, "Screenshots", "Xbox"), folder, "FolderFor");
            SelfCheckAssert.True(!folder.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal), "FolderFor has a trailing separator: " + folder);

            if (LinuxStyleSeparator())
            {
                SelfCheckAssert.True(folder.IndexOf('\\') < 0, "FolderFor has a backslash: " + folder);
            }
        }

        private static void ScreenshotDefaultName()
        {
            DateTime when = new DateTime(2026, 11, 12, 9, 5, 7);

            // D-216: the Linux-safe default used by both screenshot forms.
            string name = ScreenshotFilePaths.DefaultName(when);
            SelfCheckAssert.Equal("Screenshot-2026-11-12_09-05-07", name, "DefaultName");
            SelfCheckAssert.True(name.IndexOfAny(new[] { '/', '\\', ':' }) < 0, "DefaultName kept a separator: " + name);

            // The old Xbox form name is still computed by OldStyleDefaultName (kept for reference only).
            string old = ScreenshotFilePaths.OldStyleDefaultName(when);
            SelfCheckAssert.Equal("Screenshot-11122026 090507", old, "OldStyleDefaultName");
        }

        private static void ScreenshotTypedName()
        {
            const string fallback = "Fallback";

            SelfCheckAssert.Equal(fallback, ScreenshotFilePaths.FileNameFromText("", fallback), "empty box");
            SelfCheckAssert.Equal(fallback, ScreenshotFilePaths.FileNameFromText("   ", fallback), "blank box");
            SelfCheckAssert.Equal("my shot", ScreenshotFilePaths.FileNameFromText("my shot.png", fallback), "typed extension dropped");
            SelfCheckAssert.Equal("abc", ScreenshotFilePaths.FileNameFromText("a:b*c?", fallback), "Windows punctuation removed");
            SelfCheckAssert.Equal("ab", ScreenshotFilePaths.FileNameFromText("a\\b", fallback), "backslash removed");
            SelfCheckAssert.Equal("xyz", ScreenshotFilePaths.FileNameFromText("x|<y>z", fallback), "pipe and angle brackets removed");
            SelfCheckAssert.Equal(fallback, ScreenshotFilePaths.FileNameFromText("///", fallback), "only invalid characters gives the fallback");
            SelfCheckAssert.Equal("x", ScreenshotFilePaths.FileNameFromText("shot/x.png", fallback), "typed folder part and extension dropped (old code gave x)");
            SelfCheckAssert.Equal(fallback, ScreenshotFilePaths.FileNameFromText("CON", fallback), "Windows device name gives the fallback");
            SelfCheckAssert.Equal(fallback, ScreenshotFilePaths.FileNameFromText("com1.png", fallback), "Windows device name with extension gives the fallback");
            SelfCheckAssert.Equal("CONSOLE", ScreenshotFilePaths.FileNameFromText("CONSOLE", fallback), "a name that only starts with a device name is kept");
        }

        private static void ScreenshotNextFreePath()
        {
            string folder = Path.Combine("/tmp", "shots");
            HashSet<string> taken = new HashSet<string>(StringComparer.Ordinal)
            {
                Path.Combine(folder, "S.bmp"),
                Path.Combine(folder, "S-1.bmp")
            };

            SelfCheckAssert.Equal(Path.Combine(folder, "S-2.bmp"), ScreenshotFilePaths.NextFreePath(folder, "S", taken.Contains), "after S and S-1");
            SelfCheckAssert.Equal(Path.Combine(folder, "Free.bmp"), ScreenshotFilePaths.NextFreePath(folder, "Free", taken.Contains), "nothing taken");
        }

        private static string NewScratchFolder()
        {
            return Path.Combine(Path.GetTempPath(), "arisen-selfcheck-" + Guid.NewGuid().ToString("N"));
        }

        private static void DeleteGuardAccepts()
        {
            string root = NewScratchFolder();

            try
            {
                string folder = Path.Combine(root, "Screenshots", "Xbox");
                Directory.CreateDirectory(folder);
                string file = Path.Combine(folder, "Shot.bmp");
                File.WriteAllBytes(file, new byte[] { 0x42, 0x4D });

                SelfCheckAssert.True(ScreenshotFilePaths.IsOwnScreenshot(folder, file, File.Exists), "the saved screenshot should be deletable");
            }
            finally
            {
                IoExtensions.DeleteDirectory(root);
            }
        }

        private static void DeleteGuardRefuses()
        {
            string root = NewScratchFolder();

            try
            {
                string folder = Path.Combine(root, "Screenshots", "Xbox");
                Directory.CreateDirectory(folder);

                string outside = Path.Combine(root, "Outside.bmp");
                File.WriteAllBytes(outside, new byte[] { 1 });

                string wrongExtension = Path.Combine(folder, "notes.txt");
                File.WriteAllBytes(wrongExtension, new byte[] { 1 });

                string folderNamedBmp = Path.Combine(folder, "Dir.bmp");
                Directory.CreateDirectory(folderNamedBmp);

                // Two levels up from Screenshots/Xbox is the root, where the real file outside.bmp is.
                string traversal = folder + Path.DirectorySeparatorChar + ".." + Path.DirectorySeparatorChar + ".." + Path.DirectorySeparatorChar + "Outside.bmp";
                string missing = Path.Combine(folder, "Gone.bmp");

                SelfCheckAssert.True(!ScreenshotFilePaths.IsOwnScreenshot(folder, outside, File.Exists), "a file outside the screenshot folder was accepted");
                SelfCheckAssert.True(!ScreenshotFilePaths.IsOwnScreenshot(folder, wrongExtension, File.Exists), "a non-.bmp file was accepted");
                SelfCheckAssert.True(!ScreenshotFilePaths.IsOwnScreenshot(folder, folderNamedBmp, File.Exists), "a folder named .bmp was accepted");
                SelfCheckAssert.True(!ScreenshotFilePaths.IsOwnScreenshot(folder, traversal, File.Exists), "a ../ path that leaves the folder was accepted");
                SelfCheckAssert.True(!ScreenshotFilePaths.IsOwnScreenshot(folder, missing, File.Exists), "a missing file was accepted");
                SelfCheckAssert.True(!ScreenshotFilePaths.IsOwnScreenshot(folder, folder, File.Exists), "the folder itself was accepted");
                SelfCheckAssert.True(!ScreenshotFilePaths.IsOwnScreenshot(folder, null, File.Exists), "a null path was accepted");
                SelfCheckAssert.True(!ScreenshotFilePaths.IsOwnScreenshot(null, outside, File.Exists), "a null folder was accepted");
                SelfCheckAssert.True(!ScreenshotFilePaths.IsOwnScreenshot(folder, Path.Combine(folder, "Shot.bmp"), null), "a null file test was accepted");

                SelfCheckAssert.True(File.Exists(outside), "the refused file outside the folder must still exist");
                SelfCheckAssert.True(File.Exists(wrongExtension), "the refused non-.bmp file must still exist");
                SelfCheckAssert.True(Directory.Exists(folderNamedBmp), "the refused folder must still exist");
            }
            finally
            {
                IoExtensions.DeleteDirectory(root);
            }
        }

        // Source scan: a local path literal with a backslash is the bug (plan X39). Console-side literals such as "Hdd:\" are not
        // in these files. Lines that start with a comment marker are skipped, so the doc comments may name the old paths.
        private static readonly string[] SourceFiles =
        {
            "Forms/Tools/XBOX/New/TakeScreenshot.cs",
            "Forms/Tools/XBOX/New/DashlaunchEditor.cs",
            "Forms/Tools/XBOX/New/GameSaveResigner.cs",
            "Forms/Tools/PS3/New/ScreenshotFormBase.cs",
            "Forms/Tools/PS3/New/ScreenshotFilePaths.cs"
        };

        private static readonly Regex CharLiteral = new Regex("'(?:[^'\\\\]|\\\\.)'", RegexOptions.CultureInvariant);

        private static readonly Regex StringLiteral = new Regex("@\"(?:[^\"]|\"\")*\"|\"(?:[^\"\\\\]|\\\\.)*\"", RegexOptions.CultureInvariant);

        private static void SourceLocalLiterals()
        {
            foreach (string relative in SourceFiles)
            {
                string path = FindSource(relative);
                string[] lines = File.ReadAllText(path).Replace("\r\n", "\n").Split('\n');

                for (int i = 0; i < lines.Length; i++)
                {
                    string trimmed = lines[i].Trim();

                    if (trimmed.StartsWith("//", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    // Char literals are blanked first, so '"' and '\\' do not start a string. "\n" and the other single
                    // escapes are fine; a verbatim string with any backslash, or a normal string with an escaped backslash
                    // (two characters in the source), is a Windows-style local path.
                    string code = CharLiteral.Replace(lines[i], "''");

                    foreach (Match match in StringLiteral.Matches(code))
                    {
                        string text = match.Value;
                        bool verbatim = text.StartsWith("@", StringComparison.Ordinal);
                        bool backslash = verbatim ? text.IndexOf('\\') >= 0 : text.IndexOf("\\\\", StringComparison.Ordinal) >= 0;

                        SelfCheckAssert.True(!backslash, relative + " line " + (i + 1) + " has a backslash in a string literal: " + trimmed);
                    }
                }
            }
        }

        // Same search order as the other source checks: --source-root, the executable folder, then the working directory and its parents.
        private static string FindSource(string relative)
        {
            List<string> starts = new List<string>();

            if (SelfCheckRunner.SourceRoot != null)
            {
                starts.Add(SelfCheckRunner.SourceRoot);
            }

            // The executable folder finds the source on a plain run (bin/<config> sits under the Mono folder), as in StartupGateChecks.
            starts.Add(AppDomain.CurrentDomain.BaseDirectory);
            starts.Add(Directory.GetCurrentDirectory());

            string native = relative.Replace('/', Path.DirectorySeparatorChar);

            foreach (string start in starts)
            {
                string folder = start;

                for (int depth = 0; depth < 8 && !string.IsNullOrEmpty(folder); depth++)
                {
                    string direct = Path.Combine(folder, native);
                    string nested = Path.Combine(Path.Combine(folder, "Arisen Studio Mono"), native);

                    if (File.Exists(direct))
                    {
                        return direct;
                    }

                    if (File.Exists(nested))
                    {
                        return nested;
                    }

                    folder = Path.GetDirectoryName(folder);
                }
            }

            // SelfCheckRunner reports SKIP (StartupGateChecks.cs:12) when a message starts with "SKIP:" and --source-root is omitted.
            // That is the intended result when the source root is not given; pass --source-root to run the source checks.
            throw new SelfCheckFailure("SKIP: source file " + relative + " not found (pass --source-root <Arisen Studio Mono folder>)");
        }
    }
}
#endif

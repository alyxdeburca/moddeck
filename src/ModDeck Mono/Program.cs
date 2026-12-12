using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using ArisenStudio.Constants;
using ArisenStudio.Database;
using ArisenStudio.Extensions;
using ArisenStudio.Forms.Dialogs;
using ArisenStudio.Models.Database;
using ArisenStudio.Models.Resources;
using ArisenStudio.Runtime;
using ArisenStudio.Services.Extra;
using ArisenStudio.Shell;
using ArisenStudio.Shell.Wiring;
using Newtonsoft.Json;

namespace ArisenStudio
{
    internal static class Program
    {
        private static bool _smoke;
        private static int _exitCode;
        private static int _uiThreadId;

        // Names accepted by --form. Add one entry per dialog that needs a smoke check.
        private static readonly Dictionary<string, Func<Form>> FormFactories = new Dictionary<string, Func<Form>>
        {
            { "ReportIssueDialog", () => new ReportIssueDialog() },
            { "PackagesFaqDialog", () => new PackagesFaqDialog() },
            { "EditLoginDialog", () => new EditLoginDialog() },
            { "DataViewDialog", () => new DataViewDialog() },
            { "RequestModsDialog", () => new RequestModsDialog() },
            // Smoke factories fill in sample data so the captures show a populated layout. No file or network access.
            { "SortOptionsDialog", () => new SortOptionsDialog
                {
                    SortOptions = new List<string> { "Name", "Date Added", "Size", "Game ID" },
                    SortOption = "Date Added",
                    SortOrder = System.Windows.Forms.SortOrder.Descending
                } },
            { "BackupFileDialog", () => new BackupFileDialog
                {
                    FileName = "GAME.BIN",
                    CategoryId = "BLUS30001",
                    InstallPath = "/dev_hdd0/game/BLUS30001/USRDIR/GAME.BIN",
                    LocalPath = "C:\\Backups\\BLUS30001\\GAME.BIN"
                } },
            { "ListViewDialog", () => new ListViewDialog { Items = SampleListItems() } },
            { "EasterEgg", () => new EasterEgg() },
            { "PackageDialog", () => new Forms.Dialogs.Details.PackageDialog { PackageItem = SamplePackage() } },
            { "ApplicationDialog", () => new Forms.Dialogs.Details.ApplicationDialog { AppItem = SampleApp(), CategoryType = CategoryType.Game } },
            { "CustomModDialog", () => new Forms.Dialogs.Details.CustomModDialog { CustomItem = new CustomItemData { } } },
            { "GameModDialog", () => new Forms.Dialogs.Details.GameModDialog { ModItem = SampleMod(), CategoryType = CategoryType.Game } },
            { "GameSaveDialog", () => new Forms.Dialogs.Details.GameSaveDialog { GameSaveItem = SampleSave(), CategoryType = CategoryType.Game } },
            { "GameTrainersDialog", () => new Forms.Dialogs.Details.GameTrainersDialog { TrainerGameData = SampleTrainers() } },
            { "HomebrewDialog", () => new Forms.Dialogs.Details.HomebrewDialog { ModItem = SampleMod(), CategoryType = CategoryType.Homebrew } },
            { "HomebrewXboxDialog", () => new Forms.Dialogs.Details.HomebrewXboxDialog { ModItem = SampleMod(), CategoryType = CategoryType.Homebrew } },
            { "ResourceDialog", () => new Forms.Dialogs.Details.ResourceDialog { ModItem = SampleMod(), CategoryType = CategoryType.Resource } },
            // The six dialogs below open with their defaults: empty profile list, no model, no network.
            { "ConnectionsDialog", () => new ConnectionsDialog() },
            { "NewProfileDialog", () => new NewProfileDialog() },
            { "NewCustomDialog", () => new NewCustomDialog() },
            // Platform is set so that closing with no profiles does not open the modal platform picker.
            { "SetupWizardDialog", () => new SetupWizardDialog { Platform = Platform.PS3 } },
            { "GameCheatsDialog", () => new Forms.Dialogs.Details.GameCheatsDialog() },
            { "GamePatchesDialog", () => new Forms.Dialogs.Details.GamePatchesDialog() },
            // The three tool forms below open with their defaults: no categories, no console hooks, no network.
            { "GameRegions", () => new Forms.Tools.PS3.GameRegions() },
            { "XboxHDKey", () => new Forms.Tools.XBOX.XboxHDKey() },
            { "GameUpdatesFinder", () => new Forms.Tools.PS3.GameUpdatesFinder() },
            // The new PS3 and Xbox tool forms open with their defaults: every console hook is a stub that says "not available", so no console, file or network access.
            { "Ps3BackupFilesManager", () => new Forms.Tools.PS3.BackupFilesManager() },
            { "Ps3BootPluginsEditor", () => new Forms.Tools.PS3.BootPluginsEditor() },
            { "Ps3ConsoleManager", () => new Forms.Tools.PS3.ConsoleManager() },
            // Sample address from the documentation range (192.0.2.0/24): the stub browser only shows it as text and never opens it.
            { "Ps3GameLauncher", () => new Forms.Tools.PS3.GameLauncher { ConsoleAddress = "192.0.2.1" } },
            { "Ps3PackageFilesManager", () => new Forms.Tools.PS3.PackageFilesManager() },
            { "Ps3TakeScreenshot", () => new Forms.Tools.PS3.TakeScreenshot() },
            { "XboxConsoleManager", () => new Forms.Tools.XBOX.ConsoleManager() },
            { "XboxDashlaunchEditor", () => new Forms.Tools.XBOX.DashlaunchEditor() },
            { "XboxGameLauncher", () => new Forms.Tools.XBOX.GameLauncher() },
            { "XboxGameSaveResigner", () => new Forms.Tools.XBOX.GameSaveResigner() },
            { "XboxModuleLoader", () => new Forms.Tools.XBOX.ModuleLoader() },
            { "XboxNeighborhoodEditor", () => new Forms.Tools.XBOX.NeighborhoodEditor() },
            { "XboxTakeScreenshot", () => new Forms.Tools.XBOX.TakeScreenshot() },
            { "XboxXuidGameSpoofer", () => new Forms.Tools.XBOX.XuidGameSpoofer() },
            // Sample mod and the default not-connected console operations: an install or uninstall reports "Connect to a console first" and never touches a console or the network.
            { "TransferDialog", () => new TransferDialog { TransferType = TransferType.InstallMods, ModItem = SampleMod() } },
        };

        // Sample models for the --form smoke checks. Plain values only: no network, no file access, and the URLs are never opened.
        private static List<DownloadFiles> SampleDownloadFiles()
        {
            return new List<DownloadFiles>
            {
                new DownloadFiles { Name = "sample-mod.zip", Region = "USA", Version = "1.00", LastUpdated = new DateTime(2024, 1, 1), Url = "https://example.invalid/sample-mod.zip", InstallPaths = new List<string> { "/dev_hdd0/game/" } },
                new DownloadFiles { Name = "sample-mod-patch.zip", Region = "USA", Version = "1.01", LastUpdated = new DateTime(2024, 2, 1), Url = "https://example.invalid/sample-mod-patch.zip", InstallPaths = new List<string> { "/dev_hdd0/game/" } }
            };
        }

        private static PackageItemData SamplePackage()
        {
            return new PackageItemData
            {
                Id = 1,
                Category = "Games",
                TitleId = "BLUS30001",
                Region = "USA",
                Name = "Sample Package & Friends",
                Url = "https://example.invalid/sample.pkg",
                ContentId = "UP0000-BLUS30001_00-SAMPLE000000001",
                ModifiedDate = "2024-01-01T00:00:00",
                Size = "1048576"
            };
        }

        private static AppItemData SampleApp()
        {
            return new AppItemData
            {
                Platform = "PlayStation4",
                Id = 1,
                CategoryId = "1",
                Name = "Sample Application",
                CreatedBy = "Sample Author",
                SubmittedBy = "Sample Submitter",
                Version = "1.00",
                PlayableVersion = "1.00",
                ContentId = "UP0000-BLUS30001_00-SAMPLE000000001",
                TitleId = "BLUS30001",
                Description = "A sample application description.",
                DownloadFiles = new List<AppItemFile>
                {
                    new AppItemFile { Name = "sample-app.pkg", Version = "1.00", PlayableVersion = "1.00", LastUpdated = new DateTime(2024, 1, 1), InstallPath = "/dev_hdd0/game/" }
                }
            };
        }

        private static ModItemData SampleMod()
        {
            return new ModItemData
            {
                Platform = "PlayStation3",
                Id = 1,
                CategoryId = "1",
                Name = "Sample Mod",
                FirmwareType = "CFW",
                Region = "USA",
                CreatedBy = "Sample Author",
                SubmittedBy = "Sample Submitter",
                Version = "1.00",
                GameMode = "Single Player",
                ModType = "Mod",
                Description = "A sample mod description.",
                DownloadFiles = SampleDownloadFiles()
            };
        }

        private static GameSaveItemData SampleSave()
        {
            return new GameSaveItemData
            {
                Platform = "PlayStation3",
                Id = 1,
                CategoryId = "1",
                Name = "Sample Save",
                Region = "USA",
                LastUpdated = new DateTime(2024, 1, 1),
                CreatedBy = "Sample Author",
                SubmittedBy = "Sample Submitter",
                Version = "1.00",
                GameMode = "Single Player",
                Description = "A sample save description.",
                DownloadFiles = SampleDownloadFiles()
            };
        }

        private static TrainerGameItem SampleTrainers()
        {
            return new TrainerGameItem
            {
                TitleId = "BLUS30001",
                Description = "A sample trainer game.",
                Trainers = new List<TrainerItem>
                {
                    new TrainerItem { Name = "Sample Trainer", Type = "Trainer", LastUpdated = new DateTime(2024, 1, 1), Url = "https://example.invalid/trainer", InstallPaths = new[] { "/dev_hdd0/game/" } },
                    new TrainerItem { Name = "Sample Trainer 2", Type = "Trainer", LastUpdated = new DateTime(2024, 2, 1), Url = "https://example.invalid/trainer2", InstallPaths = new[] { "/dev_hdd0/game/" } }
                }
            };
        }

        private static List<ListViewDialogItem> SampleListItems()
        {
            List<ListViewDialogItem> items = new List<ListViewDialogItem>();
            string[] names = { "Alpha Game", "Beta Game", "Gamma Game", "Delta Game", "Epsilon Game", "Zeta Game" };
            for (int i = 0; i < names.Length; i++)
            {
                items.Add(new ListViewDialogItem { Value = "ID" + (i + 1).ToString("D4"), Name = names[i] });
            }
            return items;
        }

        [STAThread]
        private static int Main(string[] args)
        {
            // --page <key>: one page captured by PageCaptureRunner. It runs in smoke mode (temp settings, no network, no modal boxes).
            string pageKey = null;
            int pgi = Array.IndexOf(args, "--page");
            if (pgi >= 0)
            {
                if (pgi + 1 >= args.Length) { Console.WriteLine("PAGE-CAPTURE-FAIL <missing> missing key argument"); return 1; }
                pageKey = args[pgi + 1];
            }
            // --page-platform <ps3|ps4|xbox360>: with --page only. Seeds an in-memory default console profile (no file, no network).
            string pagePlatform = null;
            int ppi = Array.IndexOf(args, "--page-platform");
            if (ppi >= 0)
            {
                if (pageKey == null) { Console.WriteLine("PAGE-CAPTURE-FAIL <missing> --page-platform needs --page"); return 1; }
                if (ppi + 1 >= args.Length) { Console.WriteLine("PAGE-CAPTURE-FAIL " + pageKey + " missing platform argument"); return 1; }
                pagePlatform = args[ppi + 1];
            }
            _smoke = args.Contains("--smoke") || pageKey != null;
            // Smoke mode must not block on a modal MessageBox from a tool form. Set before any form is created or shown.
            if (_smoke)
            {
                ArisenStudio.Forms.Tools.ToolFormSupport.NonBlockingErrors = true;
                // --form does not reach FullShellIntegration.Attach/BuildDialogContext, which sets these two flags on the attach path.
                ArisenStudio.Forms.Dialogs.TransferDownloadOperations.NetworkDisabled = true;
                ArisenStudio.Forms.Dialogs.Details.GameCheatsDialog.NetworkDisabled = true;
            }
            string capture = null;
            int ci = Array.IndexOf(args, "--capture");
            if (ci >= 0)
            {
                if (ci + 1 >= args.Length) { Console.WriteLine("CAPTURE-FAIL missing path argument"); return 2; }
                capture = args[ci + 1];
            }

            string formName = null;
            Func<Form> formFactory = null;
            int fi = pageKey != null ? -1 : Array.IndexOf(args, "--form"); // --page wins: a stray --form must not run
            if (fi >= 0)
            {
                if (fi + 1 >= args.Length) { Console.WriteLine("FORM-FAIL missing name argument"); return 2; }
                formName = args[fi + 1];
                if (!FormFactories.TryGetValue(formName, out formFactory))
                {
                    Console.WriteLine("FORM-FAIL unknown form '" + formName + "'");
                    return 1;
                }
            }

            // The thread that runs the message loop. Fatal compares against it to decide whether a report window may open.
            _uiThreadId = System.Threading.Thread.CurrentThread.ManagedThreadId;
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Fatal(e.ExceptionObject);
            ArisenStudio.Extensions.HttpExtensions.EnsureStrictTlsPolicy();

            // CI: --backend-probe reaches the real backends with the app's own code (status check, DatabaseClient catalogue load,
            // one mod download) and prints PROBE-* lines. No window, no shell. Exit 0 only when all three worked.
            if (args.Contains("--backend-probe"))
            {
                return BackendProbe();
            }

            if (args.Contains("--selfcheck"))
            {
#if SELFCHECK
                // Self-check run: an unhandled exception must exit with code 1 instead of opening a message box, so reuse the smoke behaviour of Fatal.
                _smoke = true;
                // D-230: --selfcheck is non-blocking, so tool-form boxes write TOOL-NOTICE lines instead of opening modal boxes.
                ArisenStudio.Forms.Tools.ToolFormSupport.NonBlockingErrors = true;
                return ArisenStudio.Tests.SelfCheck.SelfCheckRunner.Run(args);
#else
                // The self-check files are compiled only when the SELFCHECK symbol is defined.
                Console.WriteLine("SELFCHECK-UNAVAILABLE this build does not define SELFCHECK");
                return 2;
#endif
            }

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => Fatal(e.Exception);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (pageKey != null)
            {
                // --page: one shell, one page, one PNG. PageCaptureRunner prints PAGE-CAPTURE-OK or PAGE-CAPTURE-FAIL.
                return PageCaptureRunner.Run(pageKey, capture, pagePlatform);
            }

            if (formName == null)
            {
                using (ShellForm shell = new ShellForm())
                {
                    FullShellIntegration.Attach(shell, _smoke);
                    // Q-035: a duplicate instance was reported (stderr, and the box unless non-blocking) inside Attach. Exit 0.
                    if (FullShellIntegration.AnotherInstanceRunning) { return 0; }
                    if (_smoke) { Arm(shell, capture); }
                    Application.Run(shell);
                }
            }
            else
            {
                using (Form form = formFactory())
                {
                    if (_smoke)
                    {
                        ReportIssueDialog dialog = form as ReportIssueDialog;
                        EasterEgg egg = form as EasterEgg;
                        if (dialog != null) { ArmReportIssue(dialog, capture); }
                        else
                        {
                            // Smoke mode: no image download and no modal story box, so the check never blocks or uses the network.
                            if (egg != null) { egg.LoadImageOnLoad = false; egg.ShowStoryOnLoad = false; }
                            ArmForm(form, capture);
                        }
                    }
                    Application.Run(form);
                }
            }

            // All forms are closed: release the cached page icons and the application icon (Forms/Pages/PageIcons.cs).
            ArisenStudio.Forms.Pages.PageIcons.DisposeAll();
            ArisenStudio.Forms.Pages.AppIcons.Release();
            ArisenStudio.Shell.NavIcons.DisposeAll();

            if (_smoke) { Console.WriteLine(_exitCode == 0 ? "EXIT-OK" : "EXIT-FAIL"); }
            return _exitCode;
        }

        private static void Fatal(object ex)
        {
            Console.WriteLine("UNHANDLED " + ex);
            bool onUiThread = System.Threading.Thread.CurrentThread.ManagedThreadId == _uiThreadId;
            CrashPromptAction action = CrashReportPrompt.Decide(_smoke, onUiThread);
            if (action == CrashPromptAction.ExitOnly) { Environment.Exit(1); }
            if (action == CrashPromptAction.OfferReport)
            {
                // Old Program.cs:104-121: Yes/No, and Yes opens the bug report window. Only the exception type goes to the report.
                DialogResult choice = MessageBox.Show(CrashReportPrompt.PromptText(CrashReportPrompt.TypeName(ex)), CrashReportPrompt.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Error);
                if (choice == DialogResult.Yes)
                {
                    try
                    {
                        DialogLauncher.ShowReportIssue(Form.ActiveForm, new DialogContext(), ex as Exception);
                    }
                    catch (Exception failure)
                    {
                        // A failure here must not raise another unhandled exception. Only the type is printed.
                        Console.WriteLine("REPORT-OPEN-FAIL " + failure.GetType().FullName);
                    }
                }
                return;
            }
            _ = MessageBox.Show(ex.ToString(), "ModDeck", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private static void Check(string name, Func<bool> test)
        {
            try
            {
                if (test()) { Console.WriteLine(name + "-OK"); return; }
                Console.WriteLine(name + "-FAIL assertion false");
            }
            catch (Exception ex) { Console.WriteLine(name + "-FAIL " + ex); }
            _exitCode = 1;
        }

        private static void Arm(ShellForm shell, string capture)
        {
            shell.Shown += (s, e) =>
            {
                Console.WriteLine("SHELL-SHOWN");
                Check("LINKED", () => Enum.GetValues(typeof(Platform)).Length > 0
                    && "AbC".EqualsIgnoreCase("aBc") && "a/b".RemoveInvalidChars() == "ab");
                Check("JSON", () =>
                {
                    StatsData d = JsonConvert.DeserializeObject<StatsData>("{\"totalDownloads\":5,\"totalMods\":7}");
                    return d != null && d.TotalDownloads == 5 && d.TotalMods == 7;
                });
                System.Windows.Forms.Timer t = new System.Windows.Forms.Timer { Interval = 1500 };
                t.Tick += (s2, e2) =>
                {
                    t.Stop();
                    if (capture != null) { Check("CAPTURE", () => Capture(shell, capture)); }
                    Console.WriteLine("SHELL-CLOSING");
                    shell.Close();
                };
                t.Start();
            };
        }

        private static void ArmReportIssue(ReportIssueDialog dialog, string capture)
        {
            // Recorders replace the real browser and clipboard before the form is shown.
            List<string> opened = new List<string>();
            List<string> copied = new List<string>();
            dialog.OpenUrl = url => opened.Add(url);
            dialog.CopyText = text => copied.Add(text);

            dialog.Shown += (s, e) =>
            {
                Console.WriteLine("SHOWN");
                Check("ICON", () =>
                {
                    using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ReportIssueDialog.IconResourceName))
                    {
                        if (stream == null) { return false; }
                        using (Image decoded = Image.FromStream(stream))
                        {
                            return decoded != null && dialog.Actions.Find("open").Image != null;
                        }
                    }
                });
                Check("ACTION-OPEN", () =>
                {
                    dialog.Actions.Find("open").PerformClick();
                    return opened.Count == 1 && opened[0] == IssueLinks.ReportIssue;
                });
                Check("ACTION-COPY", () =>
                {
                    dialog.Actions.Find("copy").PerformClick();
                    return copied.Count == 1 && copied[0] == dialog.UrlBox.Text;
                });
                System.Windows.Forms.Timer t = new System.Windows.Forms.Timer { Interval = 1500 };
                t.Tick += (s2, e2) =>
                {
                    t.Stop();
                    if (capture != null) { Check("CAPTURE", () => Capture(dialog, capture)); }
                    dialog.Close();
                };
                t.Start();
            };
        }

        // Generic smoke check for a dialog with no checks of its own: SHOWN, CAPTURE, then close.
        private static void ArmForm(Form form, string capture)
        {
            form.Shown += (s, e) =>
            {
                Console.WriteLine("SHOWN");
                System.Windows.Forms.Timer t = new System.Windows.Forms.Timer { Interval = 1500 };
                t.Tick += (s2, e2) =>
                {
                    t.Stop();
                    if (capture != null) { Check("CAPTURE", () => Capture(form, capture)); }
                    form.Close();
                };
                t.Start();
            };
        }

        private static int BackendProbe()
        {
            int failures = 0;
            try
            {
                AppBootstrapper.Initialize(false);

                ArisenStudio.Runtime.Startup.ServerStatus status = ArisenStudio.Runtime.Startup.StartupStatusCheck
                    .GetStatusAsync(TimeSpan.FromSeconds(20), System.Threading.CancellationToken.None, Console.WriteLine).GetAwaiter().GetResult();
                Console.WriteLine("PROBE-STATUS " + status + " (" + Urls.StatusCheck + ")");
                if (status != ArisenStudio.Runtime.Startup.ServerStatus.Up) { failures++; }

                ArisenStudio.Database.DatabaseClient client = ArisenStudio.Database.DatabaseClient.InitializeAsync(true).GetAwaiter().GetResult();
                Console.WriteLine("PROBE-CATALOGUE ps3 gameMods=" + ModCount(client.GameModsPS3) + " ps3 homebrew=" + ModCount(client.HomebrewPS3)
                    + " ps3 resources=" + ModCount(client.ResourcesPS3) + " x360 gameMods=" + ModCount(client.GameModsX360)
                    + " x360 homebrew=" + ModCount(client.HomebrewX360)
                    + " announcements=" + (client.Announcements == null ? "null" : "loaded")
                    + " favouriteGames=" + (client.FavoriteGames == null ? "null" : "loaded") + " favouriteMods=" + (client.FavoriteMods == null ? "null" : "loaded"));
                if (ModCount(client.GameModsPS3) <= 0) { failures++; }

                // One mod download through the app's own HttpExtensions.DownloadFileAsync, stopped after 12 seconds (a partial file proves the link).
                string url = null;
                string name = null;
                if (client.GameModsPS3 != null && client.GameModsPS3.Library != null)
                {
                    foreach (ArisenStudio.Models.Database.ModItemData mod in client.GameModsPS3.Library)
                    {
                        if (mod != null && mod.DownloadFiles != null && mod.DownloadFiles.Count > 0 && !string.IsNullOrEmpty(mod.DownloadFiles[0].Url))
                        {
                            url = mod.DownloadFiles[0].Url;
                            name = mod.Name;
                            break;
                        }
                    }
                }

                if (url == null)
                {
                    Console.WriteLine("PROBE-DOWNLOAD no mod with a download url");
                    failures++;
                }
                else
                {
                    string file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "arisen-probe-" + Guid.NewGuid().ToString("N") + ".bin");
                    using (System.Threading.CancellationTokenSource cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(12)))
                    {
                        bool ok;
                        try { ok = ArisenStudio.Extensions.HttpExtensions.DownloadFileAsync(url, file, null, null, null, cts.Token).GetAwaiter().GetResult(); }
                        catch (Exception ex) { ok = false; Console.WriteLine("PROBE-DOWNLOAD exception " + ex.GetType().Name + ": " + ex.Message); }
                        long size = System.IO.File.Exists(file) ? new System.IO.FileInfo(file).Length : -1;
                        Console.WriteLine("PROBE-DOWNLOAD mod='" + name + "' url=" + url + " completed=" + ok + " bytesOnDisk=" + size);
                        if (size <= 0) { failures++; }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("PROBE-ERROR " + ex.GetType().Name + ": " + ex.Message);
                failures++;
            }

            Console.WriteLine(failures == 0 ? "PROBE-OK" : "PROBE-FAIL " + failures);
            return failures == 0 ? 0 : 1;
        }

        private static int ModCount(ModsData data)
        {
            return data == null || data.Library == null ? -1 : data.Library.Count;
        }

        private static bool Capture(Form f, string path)
        {
            bool ok = false;
            try
            {
                // The real app themes every open form from Application.Idle (OldDarkSkin.Attach on the shell). A bare dialog opened
                // by --form has no shell, so theme it here, then let the layout run, to capture what the user would see.
                try { ArisenStudio.Controls.OldDarkSkin.Apply(f); Application.DoEvents(); } catch (Exception) { }
                using (Bitmap b = new Bitmap(f.Width, f.Height))
                {
                    try
                    {
                        f.DrawToBitmap(b, new Rectangle(0, 0, f.Width, f.Height));
                    }
                    catch (ArgumentException)
                    {
                        // Mono's DrawToBitmap can throw GDI+ InvalidParameter for a child it cannot draw (CI run 5 on the shell);
                        // copy the pixels the shown form really painted instead.
                        using (Graphics screen = Graphics.FromImage(b))
                        {
                            screen.CopyFromScreen(f.Location, Point.Empty, new Size(f.Width, f.Height));
                        }
                    }
                    b.Save(path, ImageFormat.Png);
                }
                ok = new System.IO.FileInfo(path).Length > 0;
                return ok;
            }
            finally
            {
                if (!ok) { PrintNonPositive(f); }
            }
        }

        // Diagnostic only: lists descendants with a non-positive width or height. Never throws, never changes the result.
        private static void PrintNonPositive(Form f)
        {
            try { WalkNonPositive(f, f.GetType().Name); }
            catch (Exception) { }
        }

        private static void WalkNonPositive(System.Windows.Forms.Control parent, string chain)
        {
            foreach (System.Windows.Forms.Control c in parent.Controls)
            {
                if (c.Width <= 0 || c.Height <= 0)
                {
                    Console.WriteLine("NONPOS type=" + c.GetType().Name + " name='" + c.Name + "' size=" + c.Width + "x" + c.Height + " chain=" + chain);
                }
                WalkNonPositive(c, chain + "/" + c.GetType().Name);
            }
        }
    }
}

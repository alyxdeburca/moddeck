using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using ArisenStudio.Database;
using ArisenStudio.Forms.Dialogs;
using ArisenStudio.Forms.Dialogs.Details;
using ArisenStudio.Forms.Tools.XBOX;
using ArisenStudio.Io;
using ArisenStudio.Models.Database;
using ArisenStudio.Models.Resources;
using ArisenStudio.Runtime;

namespace ArisenStudio.Shell
{
    /// <summary>
    /// The <c>--page &lt;key&gt;</c> switch. Opens the shell in smoke mode (temp settings folder, no database load, no
    /// network), selects one page with <see cref="ShellForm.ShowPage" />, lays it out, and saves the whole shell as
    /// <c>&lt;capture folder&gt;/&lt;key&gt;.png</c>. Same checks as <see cref="PageCaptureHarness" /> for one page: the
    /// page must be registered, must not be a <see cref="PlaceholderPage" />, and is reported with its zero-size controls.
    /// <para>
    /// Prints <c>PAGE-CAPTURE-OK &lt;key&gt;</c> (exit 0) or <c>PAGE-CAPTURE-FAIL &lt;key&gt; &lt;reason&gt;</c> (exit 1). When the
    /// navigation redirected the key to another page (PS4 Game Mods to Homebrew), the OK line ends with <c>resolved=&lt;page key&gt;</c>.
    /// A zero-size control does not fail the capture: it prints <c>PAGE-CAPTURE-WARN</c> first, then OK.
    /// </para>
    /// <para>
    /// If the page holds a <c>TabControl</c> (PageTabs wraps one, and the page's first one is used), each tab is selected in
    /// turn and saved: tab 0 as <c>&lt;key&gt;.png</c>, the others as <c>&lt;key&gt;-&lt;tab&gt;.png</c>. Prints one
    /// <c>PAGE-CAPTURE-OK &lt;key&gt; &lt;tab&gt;</c> per tab, or <c>PAGE-CAPTURE-FAIL &lt;key&gt; &lt;tab&gt; &lt;reason&gt;</c> for a
    /// tab that fails; the other tabs still run and the exit code is 1 if any tab failed.
    /// </para>
    /// UI thread only. Nothing here was compiled or run.
    /// </summary>
    internal static class PageCaptureRunner
    {
        private const int CaptureWidth = 1558; // P0-2: the Windows references are 1558x858 (858 includes the OS title bar)
        private const int CaptureHeight = 828;

        /// <summary>Captures one page and returns the process exit code: 0 on success, 1 on failure.</summary>
        /// <param name="key">A ShellPageKeys value. Anything else is rejected before the shell is created.</param>
        /// <param name="captureDirectory">The <c>--capture</c> folder. Created if missing. Must not be under UserFolders.AppData.</param>
        /// <param name="pagePlatform">The <c>--page-platform</c> value (ps3, ps4, xbox360), or null for no console profile.</param>
        public static int Run(string key, string captureDirectory, string pagePlatform = null)
        {
            if (!PageCaptureHarness.PageKeys().Contains(key))
            {
                return Fail(key, "unknown page");
            }
            if (string.IsNullOrEmpty(captureDirectory))
            {
                return Fail(key, "missing --capture folder");
            }
            Platform? seeded = null;
            if (pagePlatform != null)
            {
                seeded = ParsePagePlatform(pagePlatform);
                if (seeded == null)
                {
                    return Fail(key, "unknown --page-platform '" + pagePlatform + "' (use ps3, ps4 or xbox360)");
                }
            }

            string target;
            try
            {
                target = Path.GetFullPath(captureDirectory);
            }
            catch (Exception ex)
            {
                return Fail(key, "bad --capture folder: " + ex.Message);
            }
            // The same guard as PageCaptureHarness.Run: never write into the real user folders.
            if (IsUnder(target, UserFolders.AppData))
            {
                return Fail(key, "the --capture folder is inside the real user folders");
            }
            try
            {
                _ = Directory.CreateDirectory(target);
            }
            catch (Exception ex)
            {
                return Fail(key, "cannot create the --capture folder: " + ex.Message);
            }

            int exitCode = 1;
            bool ran = false;
            try
            {
                // The seeded profile goes in before Attach: Attach applies the platform navigation (ShellController.ApplyConnectionState
                // -> ApplyNavigationForPlatform), so a profile added after Attach would not change the leaves. AppBootstrapper.Initialize
                // is idempotent for the same mode, so calling it here does not change what Attach does.
                ConsoleProfile profile = null;
                AppBootstrapper.Initialize(true);
                if (seeded.HasValue)
                {
                    profile = AppHost.Settings.CreateDefaultProfile(seeded.Value);
                    AppHost.Settings.ConsoleProfiles.Add(profile);
                    Console.WriteLine("PAGE-PLATFORM " + pagePlatform.ToLowerInvariant() + " profile seeded in memory");
                }
                using (ShellForm shell = new ShellForm())
                {
                    string walkthroughMode = Environment.GetEnvironmentVariable("ARISEN_WALKTHROUGH");
                    bool isWalkthrough = !string.IsNullOrEmpty(walkthroughMode);
                    if (isWalkthrough)
                    {
                        shell.FormBorderStyle = FormBorderStyle.None;
                        shell.StartPosition = FormStartPosition.Manual;
                        shell.Location = Point.Empty;
                        shell.MinimumSize = new Size(CaptureWidth, CaptureHeight);
                        shell.ClientSize = new Size(CaptureWidth, CaptureHeight);
                    }
                    if (profile != null)
                    {
                        // Subscribed before Attach, so it runs before the save on close (FullShellIntegration and ShellController).
                        // The smoke settings file written at close then does not keep the seeded profile.
                        shell.FormClosing += (s, e) =>
                        {
                            _ = AppHost.Settings.ConsoleProfiles.Remove(profile);
                        };
                    }
                    // Smoke attach: settings go to a temp folder, nothing is downloaded, no single-instance guard.
                    _ = FullShellIntegration.Attach(shell, true);
                    shell.Shown += (s, e) =>
                    {
                        System.Windows.Forms.Timer t = new System.Windows.Forms.Timer { Interval = 1500 };
                        t.Tick += (s2, e2) =>
                        {
                            t.Stop();
                            ran = true;
                            if (seeded.HasValue)
                            {
                                // Seam: a seeded profile alone does not engage the console (ChangeProfile and a connect do).
                                FullShellIntegration.Controller.EngageConsoleForCapture();
                            }
                            if (isWalkthrough)
                            {
                                exitCode = RunWalkthrough(shell, walkthroughMode, target);
                            }
                            else
                            {
                                exitCode = CaptureOne(shell, key, target);
                            }
                            shell.Close();
                        };
                        t.Start();
                    };
                    Application.Run(shell);
                }
            }
            catch (Exception ex)
            {
                return Fail(key, ex.GetType().Name + ": " + ex.Message);
            }

            if (!ran)
            {
                return Fail(key, "the shell never showed");
            }
            return exitCode;
        }

        // The --page-platform value. Null for anything other than ps3, ps4 or xbox360 (case-insensitive).
        private static Platform? ParsePagePlatform(string value)
        {
            switch (value.ToLowerInvariant())
            {
                case "ps3": return Platform.PS3;
                case "ps4": return Platform.PS4;
                case "xbox360": return Platform.XBOX360;
                default: return null;
            }
        }

        private static int CaptureOne(ShellForm shell, string key, string target)
        {
            try
            {
                if (!shell.Pages.HasPage(key))
                {
                    return Fail(key, "no page is registered under this key");
                }

                // The nav leaf state, read before ShowPage. A hidden leaf makes ShowPage fall back to the page, so the exit
                // code alone cannot show that the leaf is hidden.
                Console.WriteLine("NAV-LEAF " + key + " has-leaf=" + shell.Navigation.HasLeaf(key) + " visible=" + shell.Navigation.IsLeafVisible(key));

                shell.ClientSize = new Size(CaptureWidth, CaptureHeight);
                if (!shell.ShowPage(key))
                {
                    return Fail(key, "ShellForm.ShowPage returned false");
                }
                string resolved;
                string keyProblem = PageCaptureHarness.CheckActiveKey(shell, key, out resolved);
                if (keyProblem != null)
                {
                    return Fail(key, keyProblem);
                }

                shell.PerformLayout();
                Pump(shell);
                Console.WriteLine("PAGE-CAPTURE-SCROLLBARS " + key + " " + ArisenStudio.Controls.NativeScrollBarSkin.Describe());

                // CI diagnosis (grid corner block on the list pages): every DataGridView on the page with its child controls
                // (type, bounds, Visible), and the header/row-header flags.
                DumpGrids(shell, key);

                // CI: ARISEN_RIBBON_TAB=Tools captures the page with the Tools ribbon tab selected (default: Home).
                string ribbonTab = Environment.GetEnvironmentVariable("ARISEN_RIBBON_TAB");
                if (!string.IsNullOrEmpty(ribbonTab))
                {
                    RibbonHost ribbonHost = FindRibbonHost(shell);
                    if (ribbonHost != null)
                    {
                        ribbonHost.SelectTab(ribbonTab);
                        shell.PerformLayout();
                        Pump(shell);
                    }
                }

                Control page = ActivePage(shell);
                if (page == null)
                {
                    return Fail(key, "the page host has no child control after ShowPage");
                }
                if (page is PlaceholderPage)
                {
                    return Fail(key, "still a placeholder page (its real page is not attached)");
                }

                List<string> emptyControls = new List<string>();
                CheckSizes(page, Describe(page), emptyControls);
                if (emptyControls.Count > 0)
                {
                    Console.WriteLine("PAGE-CAPTURE-WARN " + key + " " + emptyControls.Count + " control(s) with no size: " + string.Join("; ", emptyControls));
                }

                TabControl tabs = FindTabControl(page);
                if (tabs != null && tabs.TabPages.Count > 0)
                {
                    return CaptureTabs(shell, key, target, tabs, resolved);
                }

                // Font facts for the CI log (bold headings were regular in runs 40 and 41): the family choice and each label's font.
                foreach (string line in ArisenStudio.Controls.AppFonts.DiagnosticLines())
                {
                    Console.WriteLine(line);
                }
                foreach (string line in ArisenStudio.Controls.AppFonts.BoldMeasureLines())
                {
                    Console.WriteLine(line);
                }
                foreach (string line in ArisenStudio.Controls.AppFonts.BoldPathLines())
                {
                    Console.WriteLine(line);
                }
                ArisenStudio.Controls.AppFonts.DescribeLabels(page, line => Console.WriteLine(line));

                string problem = SaveShell(shell, Path.Combine(target, key + ".png"));
                if (problem != null)
                {
                    return Fail(key, problem);
                }

                Console.WriteLine("PAGE-CAPTURE-OK " + key + ResolvedSuffix(key, resolved));
                return 0;
            }
            catch (Exception ex)
            {
                // The stack trace is printed on its own lines first (CI triage: a GDI+ InvalidParameter has no other clue).
                Console.WriteLine("PAGE-CAPTURE-STACK " + key + " " + ex.ToString().Replace("\r", string.Empty).Replace("\n", " || "));
                return Fail(key, ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static int Fail(string key, string reason)
        {
            Console.WriteLine("PAGE-CAPTURE-FAIL " + key + " " + reason);
            return 1;
        }

        // " resolved=<key>" when the navigation showed another page than the one asked for (PS4 Game Mods shows Homebrew); empty otherwise.
        private static string ResolvedSuffix(string key, string resolved)
        {
            return string.IsNullOrEmpty(resolved) || resolved == key ? string.Empty : " resolved=" + resolved;
        }

        // The first TabControl under the control, depth first. The walk does not enter a TabControl.
        private static TabControl FindTabControl(Control control)
        {
            foreach (Control child in control.Controls)
            {
                TabControl tabs = child as TabControl;
                if (tabs != null)
                {
                    return tabs;
                }
                TabControl inner = FindTabControl(child);
                if (inner != null)
                {
                    return inner;
                }
            }
            return null;
        }

        // One image per tab. Tab 0 is <key>.png; the others are <key>-<tab>.png. A failing tab does not stop the rest.
        private static int CaptureTabs(ShellForm shell, string key, string target, TabControl tabs, string resolved)
        {
            int exitCode = 0;
            HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < tabs.TabPages.Count; i++)
            {
                string baseName = SafeTabName(tabs.TabPages[i].Text, i);
                string name = baseName;
                for (int n = 2; !used.Add(name); n++)
                {
                    name = baseName + "-" + n;
                }
                string fileName = (i == 0 ? key : key + "-" + name) + ".png";

                string problem;
                try
                {
                    tabs.SelectedIndex = i;
                    shell.PerformLayout();
                    Pump(shell);
                    problem = CheckTabContent(key, name, tabs, i);
                    if (problem == null)
                    {
                        problem = SaveShell(shell, Path.Combine(target, fileName), tabs.TabPages[i]);
                    }
                }
                catch (Exception ex)
                {
                    problem = ex.GetType().Name + ": " + ex.Message;
                }

                if (problem == null)
                {
                    Console.WriteLine("PAGE-CAPTURE-OK " + key + " " + name + ResolvedSuffix(key, resolved));
                }
                else
                {
                    exitCode = 1;
                    Console.WriteLine("PAGE-CAPTURE-FAIL " + key + " " + name + " " + problem);
                }
            }
            return exitCode;
        }

        // Content check for the selected tab (b102). The page must hold controls, and a control whose text says Discord
        // must appear only under the Discord tab (the settings page). Prints one PAGE-CAPTURE-CONTENT line per tab.
        // Returns null when the content is right, otherwise the reason.
        private static string CheckTabContent(string key, string tabName, TabControl tabs, int index)
        {
            TabPage page = tabs.TabPages[index];
            int count = 0;
            int discord = 0;
            CountContent(page, ref count, ref discord);
            bool isDiscordTab = string.Equals(tabs.TabPages[index].Text, "Discord", StringComparison.OrdinalIgnoreCase);
            Console.WriteLine("PAGE-CAPTURE-CONTENT " + key + " " + tabName + " selected=" + (tabs.SelectedIndex == index ? "yes" : "no")
                + " controls=" + count + " discord=" + discord);
            if (tabs.SelectedIndex != index)
            {
                return "the tab did not become selected";
            }
            if (count == 0)
            {
                return "the tab page has no controls";
            }
            string clipped = FindClipped(page);
            if (clipped != null)
            {
                Console.WriteLine("PAGE-CAPTURE-CLIPPED " + key + " " + tabName + " " + clipped);
                return "a control is cut off by its group box: " + clipped;
            }
            if (key == ShellPageKeys.Settings && !isDiscordTab && discord > 0)
            {
                return "a Discord control appears under the " + tabName + " tab";
            }
            if (key == ShellPageKeys.Settings && isDiscordTab && discord == 0)
            {
                return "the Discord tab has no Discord control";
            }
            return null;
        }

        // The first visible control whose bottom edge lies below the display area of the GroupBox that holds it (null: none).
        // This measures the live layout, so it tells a layout fault from a painting fault.
        private static string FindClipped(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                GroupBox group = child as GroupBox;
                if (group != null && group.Visible)
                {
                    string found = FindBelow(group, group);
                    if (found != null)
                    {
                        return found;
                    }
                }
                string deeper = FindClipped(child);
                if (deeper != null)
                {
                    return deeper;
                }
            }
            return null;
        }

        private static string FindBelow(GroupBox group, Control parent)
        {
            int limit = group.DisplayRectangle.Bottom + 1;
            foreach (Control child in parent.Controls)
            {
                if (!child.Visible)
                {
                    continue;
                }
                int bottom = group.PointToClient(child.PointToScreen(new Point(0, child.Height))).Y;
                if (bottom > limit)
                {
                    return "'" + (child.Text ?? string.Empty) + "' (" + child.GetType().Name + ") ends at " + bottom + ", group '" + group.Text + "' shows to " + limit
                        + " (group " + group.Size.Width + "x" + group.Size.Height + ", display " + group.DisplayRectangle
                        + ", child bounds " + child.Bounds + ", parent " + parent.GetType().Name + " " + parent.Bounds + ")";
                }
                string deeper = FindBelow(group, child);
                if (deeper != null)
                {
                    return deeper;
                }
            }
            return null;
        }

        private static void CountContent(Control parent, ref int count, ref int discord)
        {
            foreach (Control child in parent.Controls)
            {
                count++;
                if (child.Text != null && child.Text.IndexOf("Discord", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    discord++;
                }
                CountContent(child, ref count, ref discord);
            }
        }

        // ASCII letters, digits and dashes only. Any other character becomes a dash; an empty result falls back to the tab number.
        private static string SafeTabName(string text, int index)
        {
            char[] chars = (text ?? string.Empty).ToCharArray();
            for (int c = 0; c < chars.Length; c++)
            {
                bool keep = (chars[c] >= 'a' && chars[c] <= 'z') || (chars[c] >= 'A' && chars[c] <= 'Z') || (chars[c] >= '0' && chars[c] <= '9');
                if (!keep)
                {
                    chars[c] = '-';
                }
            }
            string result = new string(chars).Trim('-');
            return result.Length == 0 ? "tab" + (index + 1) : result;
        }

        // Draws the whole shell into a PNG. Returns null on success, otherwise the reason.
        // overlay: a tab page to paint again, by itself, over the shell image. Shell.DrawToBitmap on Mono paints the same tab
        // page (the last one) whichever tab is selected, although the selected page holds the right controls (b102 content check).
        private static string SaveShell(ShellForm shell, string file, TabPage overlay = null)
        {
            int width = shell.Width;
            int height = shell.Height;
            if (width <= 0 || height <= 0)
            {
                return "the shell has no size (" + width + "x" + height + ")";
            }

            // Mono's Control.DrawToBitmap creates a Bitmap per visible child and throws GDI+ InvalidParameter for a child with no
            // size (CI run 4: every page failed that way). Report each such control anywhere in the shell, and hide it for the
            // capture only (the process ends after the capture), so the rest of the screen is still saved.
            List<Control> unsized = new List<Control>();
            List<string> unsizedPaths = new List<string>();
            CollectUnsized(shell, Describe(shell), unsized, unsizedPaths);
            foreach (string unsizedPath in unsizedPaths)
            {
                Console.WriteLine("PAGE-CAPTURE-ZERO " + unsizedPath);
            }
            foreach (Control unsizedControl in unsized)
            {
                unsizedControl.Visible = false;
            }

            using (Bitmap bitmap = new Bitmap(width, height))
            {
                try
                {
                    shell.DrawToBitmap(bitmap, new Rectangle(0, 0, width, height));
                }
                catch (ArgumentException ex)
                {
                    // CI run 5: DrawToBitmap still throws GDI+ InvalidParameter for a child that is not zero-size. Fall back to the
                    // pixels the form really painted on the (virtual) display: the shell is shown, so its screen rectangle is real.
                    Console.WriteLine("PAGE-CAPTURE-FALLBACK DrawToBitmap failed (" + ex.Message + "); copying the screen rectangle instead");
                    using (Graphics screen = Graphics.FromImage(bitmap))
                    {
                        screen.CopyFromScreen(shell.Location, Point.Empty, new Size(width, height));
                    }
                }
                if (overlay != null && overlay.Width > 0 && overlay.Height > 0)
                {
                    Point at = shell.PointToClient(overlay.PointToScreen(Point.Empty));
                    using (Bitmap pageImage = new Bitmap(overlay.Width, overlay.Height))
                    using (Graphics g = Graphics.FromImage(bitmap))
                    {
                        overlay.DrawToBitmap(pageImage, new Rectangle(0, 0, overlay.Width, overlay.Height));
                        Color back = overlay.BackColor.A == 0 ? SystemColors.Control : overlay.BackColor;
                        using (SolidBrush brush = new SolidBrush(back))
                        {
                            g.FillRectangle(brush, new Rectangle(at, overlay.Size));
                        }
                        g.DrawImage(pageImage, at);
                    }
                }
                bitmap.Save(file, ImageFormat.Png);
            }
            if (new FileInfo(file).Length <= 0)
            {
                return "the PNG is empty: " + file;
            }
            return null;
        }

        // The only child of the page host is the active page (PageHost keeps the others out of Controls).
        private static Control ActivePage(ShellForm shell)
        {
            PageHost host = shell.Pages;
            return host.Controls.Count == 0 ? null : host.Controls[host.Controls.Count - 1];
        }

        // Visible controls only, as PageCaptureHarness does.
        private static void DumpGrids(Control parent, string key)
        {
            foreach (Control child in parent.Controls)
            {
                if (child.GetType().Name.IndexOf("Announcement", StringComparison.Ordinal) >= 0
                    || (parent.Parent != null && parent.Parent.GetType().Name.IndexOf("Announcement", StringComparison.Ordinal) >= 0))
                {
                    Console.WriteLine("PAGE-CAPTURE-ANN " + key + " " + child.GetType().Name + " name=" + child.Name + " bounds=" + child.Bounds
                        + " visible=" + child.Visible + " dock=" + child.Dock + " parent=" + parent.GetType().Name + " parentBounds=" + parent.Bounds);
                }

                DataGridView grid = child as DataGridView;
                if (grid != null && grid.Visible)
                {
                    Console.WriteLine("PAGE-CAPTURE-GRID " + key + " " + Describe(grid) + " bounds=" + grid.Bounds + " headersVisible=" + grid.ColumnHeadersVisible
                        + " rowHeadersVisible=" + grid.RowHeadersVisible + " rowHeadersWidth=" + grid.RowHeadersWidth + " topLeft=" + (grid.TopLeftHeaderCell == null ? "null" : "set")
                        + " scrollBars=" + grid.ScrollBars + " columns=" + grid.Columns.Count + " rows=" + grid.Rows.Count);
                    foreach (Control inner in grid.Controls)
                    {
                        Console.WriteLine("PAGE-CAPTURE-GRID-CHILD " + key + " " + inner.GetType().Name + " bounds=" + inner.Bounds + " visible=" + inner.Visible);
                    }
                }

                DumpGrids(child, key);
            }
        }

        private static RibbonHost FindRibbonHost(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                RibbonHost host = child as RibbonHost;
                if (host != null)
                {
                    return host;
                }

                RibbonHost nested = FindRibbonHost(child);
                if (nested != null)
                {
                    return nested;
                }
            }

            return null;
        }

        private static void CollectUnsized(Control control, string path, IList<Control> controls, IList<string> paths)
        {
            foreach (Control child in control.Controls)
            {
                if (!child.Visible)
                {
                    continue;
                }

                string childPath = path + "/" + Describe(child);
                if (child.Width <= 0 || child.Height <= 0)
                {
                    controls.Add(child);
                    paths.Add(childPath + " (" + child.Width + "x" + child.Height + ")");
                }
                else
                {
                    CollectUnsized(child, childPath, controls, paths);
                }
            }
        }

        private static void CheckSizes(Control control, string path, IList<string> problems)
        {
            if (control.Width <= 0 || control.Height <= 0)
            {
                problems.Add(path + " (" + control.Width + "x" + control.Height + ")");
            }

            foreach (Control child in control.Controls)
            {
                if (child.Visible)
                {
                    CheckSizes(child, path + "/" + Describe(child), problems);
                }
            }
        }

        private static string Describe(Control control)
        {
            string type = control.GetType().Name;
            return string.IsNullOrEmpty(control.Name) ? type : control.Name + ":" + type;
        }

        private static void Pump(Form form)
        {
            // Let the layout and the first paint of the page run (OnPageShown may load data on the UI thread).
            for (int i = 0; i < 3; i++)
            {
                Application.DoEvents();
            }
            form.PerformLayout();
        }

        private static int RunWalkthrough(ShellForm shell, string mode, string target)
        {
            try
            {
                shell.Location = Point.Empty;
                shell.ClientSize = new Size(CaptureWidth, CaptureHeight);
                string startPage = mode == "details" ? ShellPageKeys.GameMods : ShellPageKeys.Dashboard;
                _ = shell.ShowPage(startPage);
                shell.PerformLayout();
                Pump(shell);
                Pause(shell, 500);

                // Signal external X11 recorder (ffmpeg -f x11grab) that the live window is rendered and ready.
                File.WriteAllText(Path.Combine(target, "ready"), "ready\n");
                Pause(shell, 450);

                if (string.Equals(mode, "libraries", StringComparison.OrdinalIgnoreCase))
                {
                    WalkthroughLibraries(shell, target);
                }
                else if (string.Equals(mode, "details", StringComparison.OrdinalIgnoreCase))
                {
                    WalkthroughDetails(shell, target);
                }
                else if (string.Equals(mode, "xbox", StringComparison.OrdinalIgnoreCase))
                {
                    WalkthroughXbox(shell, target);
                }
                else
                {
                    return Fail(mode, "unknown ARISEN_WALKTHROUGH mode");
                }

                Pause(shell, 450);
                File.WriteAllText(Path.Combine(target, "done"), "done\n");
                Pause(shell, 300);
                Console.WriteLine("WALKTHROUGH-OK " + mode);
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine("WALKTHROUGH-FAIL " + mode + " " + ex.ToString().Replace("\r", string.Empty).Replace("\n", " || "));
                try { File.WriteAllText(Path.Combine(target, "done"), "fail\n"); } catch { }
                return 1;
            }
        }

        private static void WalkthroughLibraries(ShellForm shell, string target)
        {
            // 1. Dashboard with live stats & announcements.
            Pause(shell, 2000);

            // 2. Game Mods: type a real filter live and step selection through matching rows.
            ShowAndSettle(shell, ShellPageKeys.GameMods, 1400);
            TextBox search = FindFirst<TextBox>(ActivePage(shell));
            if (search != null)
            {
                search.Focus();
                string query = "Call of Duty";
                for (int i = 1; i <= query.Length; i++)
                {
                    search.Text = query.Substring(0, i);
                    search.SelectionStart = i;
                    Pause(shell, 90);
                }
                Pause(shell, 1400);
                SaveScreen(shell, Path.Combine(target, "live-game-mods-filtered.png"));

                DataGridView grid = FindFirst<DataGridView>(ActivePage(shell));
                if (grid != null && grid.Rows.Count > 3)
                {
                    int visibleCol = -1;
                    for (int c = 0; c < grid.Columns.Count; c++)
                    {
                        if (grid.Columns[c].Visible)
                        {
                            visibleCol = c;
                            break;
                        }
                    }
                    for (int r = 1; r <= 3; r++)
                    {
                        grid.ClearSelection();
                        grid.Rows[r].Selected = true;
                        if (visibleCol >= 0)
                        {
                            grid.CurrentCell = grid.Rows[r].Cells[visibleCol];
                        }
                        Pause(shell, 650);
                    }
                }
                search.Text = string.Empty;
                Pause(shell, 600);
            }

            // 3. Browse across the main libraries and file manager.
            ShowAndSettle(shell, ShellPageKeys.PkgStore, 1800);
            ShowAndSettle(shell, ShellPageKeys.Homebrew, 1600);
            ShowAndSettle(shell, ShellPageKeys.Resources, 1600);
            ShowAndSettle(shell, ShellPageKeys.Trainers, 1800);
            ShowAndSettle(shell, ShellPageKeys.FileManager, 1600);
        }

        private static void WalkthroughDetails(ShellForm shell, string target)
        {
            ShowAndSettle(shell, ShellPageKeys.GameMods, 1300);

            ModItemData mod = PickLiveMod();
            if (mod != null)
            {
                using (GameModDialog dialog = new GameModDialog())
                {
                    dialog.CategoryType = CategoryType.Game;
                    dialog.ModItem = mod;
                    dialog.Categories = FullShellIntegration.Dialogs == null ? null : FullShellIntegration.Dialogs.Categories;
                    ShowCentered(shell, dialog);
                    Pause(shell, 2000);
                    SaveFormBitmap(dialog, Path.Combine(target, "live-game-mod-details.png"));
                    SaveScreen(shell, Path.Combine(target, "live-game-mod-details-shell.png"));

                    TabControl tabs = FindTabControl(dialog);
                    if (tabs != null && tabs.TabPages.Count > 1)
                    {
                        tabs.SelectedIndex = 1;
                        dialog.PerformLayout();
                        Pause(shell, 2000);
                        SaveFormBitmap(dialog, Path.Combine(target, "live-game-mod-downloads-tab.png"));
                    }
                    dialog.Close();
                }
                Pause(shell, 500);
            }

            RibbonHost ribbon = FindRibbonHost(shell);
            if (ribbon != null)
            {
                ribbon.SelectTab(RibbonHost.ToolsTab);
                shell.PerformLayout();
                Pause(shell, 1800);
                SaveScreen(shell, Path.Combine(target, "live-tools-tab.png"));
                ribbon.SelectTab(RibbonHost.HomeTab);
                shell.PerformLayout();
                Pause(shell, 500);
            }

            ShowAndSettle(shell, ShellPageKeys.Settings, 1200);
            TabControl settingsTabs = FindTabControl(ActivePage(shell));
            if (settingsTabs != null)
            {
                int count = Math.Min(settingsTabs.TabPages.Count, 4);
                for (int i = 1; i < count; i++)
                {
                    settingsTabs.SelectedIndex = i;
                    shell.PerformLayout();
                    Pause(shell, 1100);
                }
            }

            ShowAndSettle(shell, ShellPageKeys.About, 1800);
        }

        private static void WalkthroughXbox(ShellForm shell, string target)
        {
            Pause(shell, 1500);
            SaveScreen(shell, Path.Combine(target, "live-xbox360-dashboard.png"));

            ShowAndSettle(shell, ShellPageKeys.Trainers, 1800);
            SaveScreen(shell, Path.Combine(target, "live-xbox360-trainers.png"));

            ShowAndSettle(shell, ShellPageKeys.GameMods, 1800);
            SaveScreen(shell, Path.Combine(target, "live-xbox360-game-mods.png"));

            ShowAndSettle(shell, ShellPageKeys.Homebrew, 1400);
            SaveScreen(shell, Path.Combine(target, "live-xbox360-homebrew.png"));

            RibbonHost ribbon = FindRibbonHost(shell);
            if (ribbon != null)
            {
                ribbon.SelectTab(RibbonHost.ToolsTab);
                shell.PerformLayout();
                Pause(shell, 1800);
                SaveScreen(shell, Path.Combine(target, "live-xbox360-tools.png"));
            }

            using (GameSaveResigner resigner = new GameSaveResigner())
            {
                ShowCentered(shell, resigner);
                Pause(shell, 1600);
                resigner.Close();
            }
            Pause(shell, 350);

            using (XuidGameSpoofer spoofer = new XuidGameSpoofer())
            {
                ShowCentered(shell, spoofer);
                Pause(shell, 1600);
                spoofer.Close();
            }
            Pause(shell, 350);

            if (ribbon != null)
            {
                ribbon.SelectTab(RibbonHost.HomeTab);
                shell.PerformLayout();
                Pause(shell, 400);
            }

            using (SetupWizardDialog wizard = new SetupWizardDialog { Platform = Platform.XBOX360 })
            {
                ShowCentered(shell, wizard);
                Pause(shell, 1600);
                SaveFormBitmap(wizard, Path.Combine(target, "live-setup-step1.png"));

                Button next = FindButtonByPrefix(wizard, "Next");
                if (next != null)
                {
                    next.PerformClick();
                    Pause(shell, 1600);
                    SaveFormBitmap(wizard, Path.Combine(target, "live-setup-step2.png"));

                    next.PerformClick();
                    Pause(shell, 1600);
                    SaveFormBitmap(wizard, Path.Combine(target, "live-setup-step3.png"));
                }
                wizard.Close();
            }
        }

        private static ModItemData PickLiveMod()
        {
            if (FullShellIntegration.Dialogs == null || FullShellIntegration.Dialogs.Database == null
                || FullShellIntegration.Dialogs.Database.GameModsPS3 == null
                || FullShellIntegration.Dialogs.Database.GameModsPS3.Library == null)
            {
                return null;
            }

            ModItemData fallback = null;
            foreach (ModItemData item in FullShellIntegration.Dialogs.Database.GameModsPS3.Library)
            {
                if (item == null || item.DownloadFiles == null || item.DownloadFiles.Count == 0)
                {
                    continue;
                }
                if (fallback == null)
                {
                    fallback = item;
                }
                if (!string.IsNullOrWhiteSpace(item.Description) && item.Description.Length >= 40)
                {
                    return item;
                }
            }
            return fallback;
        }

        private static void ShowAndSettle(ShellForm shell, string pageKey, int pauseMs)
        {
            _ = shell.ShowPage(pageKey);
            shell.PerformLayout();
            Pump(shell);
            Pause(shell, pauseMs);
        }

        private static void ShowCentered(ShellForm shell, Form dialog)
        {
            dialog.StartPosition = FormStartPosition.Manual;
            dialog.Show(shell);
            int x = Math.Max(0, (shell.Width - dialog.Width) / 2);
            int y = Math.Max(0, (shell.Height - dialog.Height) / 2);
            dialog.Location = new Point(x, y);
            dialog.PerformLayout();
            dialog.Refresh();
            Pump(shell);
        }

        private static void Pause(Form form, int ms)
        {
            DateTime end = DateTime.UtcNow.AddMilliseconds(ms);
            while (DateTime.UtcNow < end)
            {
                Application.DoEvents();
                Thread.Sleep(20);
            }
            if (form != null && !form.IsDisposed)
            {
                form.Refresh();
                Application.DoEvents();
            }
        }

        private static T FindFirst<T>(Control root) where T : Control
        {
            if (root == null)
            {
                return null;
            }
            foreach (Control child in root.Controls)
            {
                T match = child as T;
                if (match != null && match.Visible)
                {
                    return match;
                }
                T nested = FindFirst<T>(child);
                if (nested != null)
                {
                    return nested;
                }
            }
            return null;
        }

        private static Button FindButtonByPrefix(Control root, string prefix)
        {
            if (root == null)
            {
                return null;
            }
            foreach (Control child in root.Controls)
            {
                Button btn = child as Button;
                if (btn != null && btn.Text != null && btn.Text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return btn;
                }
                Button nested = FindButtonByPrefix(child, prefix);
                if (nested != null)
                {
                    return nested;
                }
            }
            return null;
        }

        private static void SaveScreen(ShellForm shell, string path)
        {
            using (Bitmap bmp = new Bitmap(CaptureWidth, CaptureHeight))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen(Point.Empty, Point.Empty, new Size(CaptureWidth, CaptureHeight));
                }
                bmp.Save(path, ImageFormat.Png);
            }
        }

        private static void SaveFormBitmap(Form form, string path)
        {
            if (form == null || form.Width <= 0 || form.Height <= 0)
            {
                return;
            }
            using (Bitmap bmp = new Bitmap(form.Width, form.Height))
            {
                try
                {
                    form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                }
                catch (ArgumentException)
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.CopyFromScreen(form.Location, Point.Empty, form.Size);
                    }
                }
                bmp.Save(path, ImageFormat.Png);
            }
        }

        private static bool IsUnder(string path, string folder)
        {
            if (string.IsNullOrEmpty(folder))
            {
                return false;
            }
            string full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }
    }
}

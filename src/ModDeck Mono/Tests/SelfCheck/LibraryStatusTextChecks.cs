#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Forms.Pages.Library;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Offline checks for LibraryStatusText.Display and LibraryFilterChoice.ValueOf (Forms/Pages/Library/LibrarySupport.cs).
    /// The status display uses the old localized keys with the old English fallback; the filter keeps the English constants.
    /// Pure: no controls. Not compiled or run when written.
    /// Registration: <c>LibraryStatusTextChecks.AddTo(cases);</c> inside SelfCheckRunner.Run next to the Library checks, and
    /// <c>Tests\SelfCheck\LibraryStatusTextChecks.cs</c> as a Compile line in the csproj (see REQUESTS.md, Bonnard).
    /// </summary>
    internal static class LibraryStatusTextChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("LibraryStatusText.Display.InstalledFallback", InstalledFallback));
            cases.Add(new SelfCheckCase("LibraryStatusText.Display.DownloadedFallback", DownloadedFallback));
            cases.Add(new SelfCheckCase("LibraryStatusText.Display.NotInstalledOldCapital", NotInstalledOldCapital));
            cases.Add(new SelfCheckCase("LibraryStatusText.Display.TranslatedKeyUsed", TranslatedKeyUsed));
            cases.Add(new SelfCheckCase("LibraryStatusText.Display.TransferTextUnchanged", TransferTextUnchanged));
            cases.Add(new SelfCheckCase("LibraryStatusText.Display.TransferStatusesMapped", TransferStatusesMapped));
            cases.Add(new SelfCheckCase("LibraryStatusText.Display.TransferStatusKeysUsed", TransferStatusKeysUsed));
            cases.Add(new SelfCheckCase("LibraryStatusText.Display.NullTranslatorReturnsRaw", NullTranslatorReturnsRaw));
            cases.Add(new SelfCheckCase("LibraryStatusText.Display.EmptyIsEmpty", EmptyIsEmpty));
            cases.Add(new SelfCheckCase("LibraryFilterChoice.ValueOf.ChoiceGivesValue", ChoiceGivesValue));
            cases.Add(new SelfCheckCase("LibraryFilterChoice.ValueOf.StringGivesItself", StringGivesItself));
            cases.Add(new SelfCheckCase("LibraryFilterChoice.ValueOf.NullGivesNull", NullGivesNull));
        }

        // Identity translator: returns the fallback, as PageUi.Text does when the key is missing.
        private static string Fallback(string key, string fallback)
        {
            return fallback;
        }

        private static void InstalledFallback()
        {
            SelfCheckAssert.Equal("Installed", LibraryStatusText.Display(LibraryStatus.Installed, Fallback), "installed, English fallback");
        }

        private static void DownloadedFallback()
        {
            SelfCheckAssert.Equal("Downloaded", LibraryStatusText.Display(LibraryStatus.Downloaded, Fallback), "downloaded, English fallback");
        }

        private static void NotInstalledOldCapital()
        {
            // The filter constant is "Not installed"; the shown text is the old en_US "Not Installed" (LABEL_NOT_INSTALLED).
            SelfCheckAssert.Equal("Not Installed", LibraryStatusText.Display(LibraryStatus.NotInstalled, Fallback), "not installed, old English text");
        }

        private static void TranslatedKeyUsed()
        {
            string seen = null;
            Func<string, string, string> translate = (key, fallback) =>
            {
                seen = key;
                return "Installiert";
            };
            SelfCheckAssert.Equal("Installiert", LibraryStatusText.Display(LibraryStatus.Installed, translate), "translator result is shown");
            SelfCheckAssert.Equal("LABEL_INSTALLED", seen, "old key passed to the translator");
        }

        private static void TransferTextUnchanged()
        {
            SelfCheckAssert.Equal("Verifying...", LibraryStatusText.Display("Verifying...", Fallback), "a text with no key is shown as it is");
        }

        private static void TransferStatusesMapped()
        {
            SelfCheckAssert.Equal("Downloading", LibraryStatusText.Display(LibraryStatus.Downloading, Fallback), "downloading, no ellipsis");
            SelfCheckAssert.Equal("Installing", LibraryStatusText.Display(LibraryStatus.Installing, Fallback), "installing, no ellipsis");
            SelfCheckAssert.Equal("Uninstalling", LibraryStatusText.Display(LibraryStatus.Uninstalling, Fallback), "uninstalling, no ellipsis");
        }

        private static void TransferStatusKeysUsed()
        {
            List<string> keys = new List<string>();
            Func<string, string, string> record = (key, fallback) =>
            {
                keys.Add(key);
                return fallback;
            };
            LibraryStatusText.Display(LibraryStatus.Downloading, record);
            LibraryStatusText.Display(LibraryStatus.Installing, record);
            LibraryStatusText.Display(LibraryStatus.Uninstalling, record);
            SelfCheckAssert.Equal("DOWNLOADING,INSTALLING,UNINSTALLING", string.Join(",", keys), "old keys of the row writer (MainWindow.cs:10166)");
        }

        private static void NullTranslatorReturnsRaw()
        {
            SelfCheckAssert.Equal(LibraryStatus.Installed, LibraryStatusText.Display(LibraryStatus.Installed, null), "no translator: raw value");
        }

        private static void EmptyIsEmpty()
        {
            SelfCheckAssert.Equal(string.Empty, LibraryStatusText.Display(null, Fallback), "null status shows empty text");
        }

        private static void ChoiceGivesValue()
        {
            LibraryFilterChoice choice = new LibraryFilterChoice(LibraryStatus.NotInstalled, "Not Installed");
            SelfCheckAssert.Equal(LibraryStatus.NotInstalled, LibraryFilterChoice.ValueOf(choice), "filter matches the raw value");
            SelfCheckAssert.Equal("Not Installed", choice.ToString(), "drop-down shows the text");
        }

        private static void StringGivesItself()
        {
            SelfCheckAssert.Equal("Category", LibraryFilterChoice.ValueOf("Category"), "plain string item");
        }

        private static void NullGivesNull()
        {
            SelfCheckAssert.Equal((string)null, LibraryFilterChoice.ValueOf(null), "no item");
        }
    }
}
#endif

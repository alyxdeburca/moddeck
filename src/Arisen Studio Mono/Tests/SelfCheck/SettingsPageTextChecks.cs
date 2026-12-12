#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Forms.Pages;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Pins the Settings page English fallbacks to the old app's en_US.resx text (decoded), and the base-directory note
    /// to the old runtime text (MainWindow.cs:4885). Pure string checks: no form is created, nothing is shown.
    /// The literal list below is copied from Languages/en_US.resx of the old app; it is not read from the port's table.
    /// Registration: add <c>SettingsPageTextChecks.AddTo(cases);</c> to SelfCheckRunner.Run, and add
    /// <c>Tests\SelfCheck\SettingsPageTextChecks.cs</c> to the csproj (see README-apply-c.md).
    /// </summary>
    internal static class SettingsPageTextChecks
    {
        // Flat list: key, then the old en_US text. Order follows the page.
        private static readonly string[] OldEnUs =
        {
            "LANGUAGE", "Language",
            "HELP_TRANSLATE", "Help translate ModDeck on Crowdin",
            "CUSTOMIZATION", "Customization",
            "AUTOMATION", "Automation",
            "USE_FORMATTED_FILE_SIZES", "Use formatted file sizes (e.g. \"3 MB\")",
            "USE_RELATIVE_TIMES", "Use relative times (e.g. \"3 months ago\")",
            "SHOW_GAMES_IN_EXTERNAL_DEVICES", "Show games list from external device",
            "AUTO_DETECT_GAME_TITLES", "Automatically detect game titles",
            "AUTO_LOAD_DIRECTORY_LISTINGS", "Automatically load directory listings",
            "REMEMBER_CONSOLE_DIRECTORY_PATH", "Remember last console directory path",
            "REMEMBER_LOCAL_DIRECTORY_PATH", "Remember last local directory path",
            "AUTO_DETECT_GAME_REGIONS", "Automatically detect game regions*",
            "INSTALL_MODS_TO_LOCAL_USB", "Install Game Mods/Plugins to local USB device",
            "INSTALL_HOMEBREW_TO_LOCAL_USB", "Install Homebrew to local USB device",
            "INSTALL_RESOURCES_TO_LOCAL_USB", "Install Resources to local USB device",
            "INSTALL_PACKAGES_TO_LOCAL_USB", "Install Packages to local USB device",
            "INSTALL_GAME_SAVES_TO_LOCAL_USB", "Install Game Saves to local USB device",
            "AUTO_DELETE_FILES_AFTER_INSTALLING", "Automatically delete local files after installing",
            "REMEMBER_GAME_REGIONS_WHEN_INSTALLING", "Remember game regions when installing",
            "ALWAYS_BACKUP_GAME_FILES", "Always backup current game files",
            "LABEL_INSTALL_IGNORE_REGIONS", "Force install unsupported regions*",
            "PACKAGES_INSTALL_FILE_PATH", "Packages Install File Path",
            "LAUNCH_FILE_PATH", "launch.ini File Path",
            "LABEL_APP_DATA", "App Data",
            "LABEL_DOWNLOADS", "Downloads",
            "LABEL_TEMP_FOLDER", "Temp Folder",
            "REFER_TO_BASE_DIRECTORY", "Use %BASE_DIR% to refer to the Base Directory.",
            "DIRECTORIES_MUST_BE_WRITABLE", "All directories must be writable.",
            "CLEAR_CACHE", "Clear Cache",
            "CLEAR_LOCAL_CACHE_ON_CLOSE", "Clear local cache on close",
            "CLEAR_CACHE_RESTART", "Clear && Restart",
            "RICH_PRESENCE", "Rich Presence",
            "SHOW_CURRENT_GAME_PLAYING", "Show current game playing"
        };

        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("SettingsPageText.FallbackTableMatchesOldEnUs", FallbackTableMatchesOldEnUs));
            cases.Add(new SelfCheckCase("SettingsPageText.FallbackTableHasNoExtraKeys", FallbackTableHasNoExtraKeys));
            cases.Add(new SelfCheckCase("SettingsPageText.MnemonicEscapeBecomesAmpersand", MnemonicEscapeBecomesAmpersand));
            cases.Add(new SelfCheckCase("SettingsPageText.LocalizerTextWinsThenEnglish", LocalizerTextWinsThenEnglish));
            cases.Add(new SelfCheckCase("SettingsPageText.UnknownKeyShowsKey", UnknownKeyShowsKey));
            cases.Add(new SelfCheckCase("SettingsPageText.BaseDirectoryNoteIsOldRuntimeText", BaseDirectoryNoteIsOldRuntimeText));
        }

        // Every key in the literal list gives the old en_US text as its English fallback.
        private static void FallbackTableMatchesOldEnUs()
        {
            for (int i = 0; i < OldEnUs.Length; i += 2)
            {
                SelfCheckAssert.Equal(OldEnUs[i + 1], SettingsPage.EnglishFor(OldEnUs[i]), "English fallback of " + OldEnUs[i]);
            }
        }

        // The table holds exactly the literal list, nothing more and nothing less.
        private static void FallbackTableHasNoExtraKeys()
        {
            SelfCheckAssert.Equal(OldEnUs.Length / 2, SettingsPage.EnglishByKey.Count, "number of keys in the fallback table");
        }

        private static void MnemonicEscapeBecomesAmpersand()
        {
            SelfCheckAssert.Equal("Clear & Restart", SettingsPage.UnescapeMnemonic("Clear && Restart"), "CLEAR_CACHE_RESTART on screen");
            SelfCheckAssert.Equal("Clear & Restart", SettingsPage.LocalizedCaption(null, "CLEAR_CACHE_RESTART"), "button caption without a localizer");
        }

        // A non-empty localizer answer is shown; a null or empty answer gives the old English text (PageUi.Text rule).
        private static void LocalizerTextWinsThenEnglish()
        {
            Func<string, string> translated = key => key == "LANGUAGE" ? "Idioma" : null;
            SelfCheckAssert.Equal("Idioma", SettingsPage.LocalizedCaption(translated, "LANGUAGE"), "translated caption");
            SelfCheckAssert.Equal("Customization", SettingsPage.LocalizedCaption(translated, "CUSTOMIZATION"), "untranslated key falls back");
            Func<string, string> empty = key => string.Empty;
            SelfCheckAssert.Equal("Rich Presence", SettingsPage.LocalizedCaption(empty, "RICH_PRESENCE"), "empty localizer answer falls back");
        }

        private static void UnknownKeyShowsKey()
        {
            SelfCheckAssert.Equal("NOT_A_REAL_KEY", SettingsPage.EnglishFor("NOT_A_REAL_KEY"), "a gap shows the key on screen");
        }

        // Old MainWindow.cs:4885 at runtime: "%BASE_DIR%" text, a blank line, then the writable line. CRLF is this port's line break.
        private static void BaseDirectoryNoteIsOldRuntimeText()
        {
            SelfCheckAssert.Equal(
                "Use %BASE_DIR% to refer to the Base Directory.\r\n\r\nAll directories must be writable.",
                SettingsPage.BaseDirectoryNote(null),
                "base-directory note, English");
        }
    }
}
#endif

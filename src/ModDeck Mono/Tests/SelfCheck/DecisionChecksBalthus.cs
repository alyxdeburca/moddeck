#if SELFCHECK
using System.Collections.Generic;
using ArisenStudio.Localization;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Pure checks for settled decisions owned by Balthus (grant 20): D-124 (a save refuses a colon or slash in a custom mod name)
    /// and D-227 (the five fallback texts equal the en_US text). Registration: <c>DecisionChecksBalthus.AddTo(cases);</c> in
    /// SelfCheckRunner.Run, and <c>Tests\SelfCheck\DecisionChecksBalthus.cs</c> in the csproj.
    /// Not pure, so not checked here (builder checks, see MORNING-RUNBOOK.md): D-46 (dialog language wiring), D-226 (the package
    /// texts reach the screen), Q-058 (manager AutoScroll), Q-106 (launcher reopen), Q-109 (the selected-count total under --only).
    /// </summary>
    internal static class DecisionChecksBalthus
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("Decision.D124.BackslashAndBlankRefusedOnSave", BackslashAndBlankRefusedOnSave));
            cases.Add(new SelfCheckCase("Decision.D227.FallbacksEqualEnUs", FallbacksEqualEnUs));
        }

        // D-124: "Users can open legacy custom mods with ':' or '/' in their name, but saving requires a SafePath-valid name."
        // CustomModRules.IsSafeName is the save rule (CustomModRules.cs:118). Colon and slash are covered by DecisionRowsChecks
        // (Beckmann); this case adds the backslash and the blank name, which that file does not check.
        private static void BackslashAndBlankRefusedOnSave()
        {
            SelfCheckAssert.True(!CustomModRules.IsSafeName("Mod\\Name"), "a backslash in the name is refused on save");
            SelfCheckAssert.True(!CustomModRules.IsSafeName("   "), "a blank name is refused on save");
        }

        // D-227: the en_US text of the five keys is what the code fallbacks must equal. This checks the table; the call-site literals
        // are compared with the table by the regenerated audit (l10n-audit.tsv "code fallbacks differ" lines), not by this case.
        private static void FallbacksEqualEnUs()
        {
            Expect("XUID_GET_ERROR", "There was an error getting the XUID. Remember, you must be online for this function to work!");
            Expect("XUID_SET_ERROR", "Unable to set the XUID for game.");
            Expect("RESTORE_DEFAULT_FILE", "Do you really want to restore to the default file? All changes will be lost.");
            Expect("CREATE_BACKUP_FILE", "You must first create a backup file to restore.");
            Expect("LABEL_IMAGE_SIZE_TOO_BIG", "Image file size is too big!");
        }

        private static void Expect(string key, string text)
        {
            string found;
            SelfCheckAssert.True(EnglishKeyTable.DefinedInEnUs.TryGetValue(key, out found), key + " is defined in en_US");
            SelfCheckAssert.Equal(text, found, key + " en_US text");
        }
    }
}
#endif

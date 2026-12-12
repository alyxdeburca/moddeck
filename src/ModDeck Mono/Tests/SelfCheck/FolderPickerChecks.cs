#if SELFCHECK
using System;
using System.Collections.Generic;
using System.IO;
using ArisenStudio.Shell.Wiring;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Offline checks for FolderPickRules, the decision behind the ribbon Downloads Folder picker (old MainWindow.cs:701-716).
    /// No dialog is opened and no folder is created or deleted. The existence answer is either a fake delegate or
    /// Directory.Exists on a GUID-named path that is never created, so the result does not depend on the machine.
    /// Registration: add <c>FolderPickerChecks.AddTo(cases);</c> to SelfCheckRunner.Run after IntegrationChecks.AddTo, and
    /// add <c>Tests\SelfCheck\FolderPickerChecks.cs</c> to the csproj.
    /// </summary>
    internal static class FolderPickerChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("FolderPicker.Decide.CancelledOnNull", CancelledOnNull));
            cases.Add(new SelfCheckCase("FolderPicker.Decide.CancelledOnEmpty", CancelledOnEmpty));
            cases.Add(new SelfCheckCase("FolderPicker.Decide.MissingFolder", MissingFolder));
            cases.Add(new SelfCheckCase("FolderPicker.Decide.ExistingFolder", ExistingFolder));
            cases.Add(new SelfCheckCase("FolderPicker.Decide.NullCheckerThrows", NullCheckerThrows));
        }

        private static void CancelledOnNull()
        {
            bool asked = false;
            FolderPickRules.PickOutcome outcome = FolderPickRules.Decide(null, delegate (string p) { asked = true; return true; });
            SelfCheckAssert.Equal(FolderPickRules.PickOutcome.Cancelled, outcome, "null pick is a cancel");
            SelfCheckAssert.True(!asked, "the existence check is not asked for a cancelled dialog");
        }

        private static void CancelledOnEmpty()
        {
            SelfCheckAssert.Equal(FolderPickRules.PickOutcome.Cancelled,
                FolderPickRules.Decide(string.Empty, delegate (string p) { return true; }), "empty pick is a cancel");
        }

        private static void MissingFolder()
        {
            string missing = Path.Combine(Path.GetTempPath(), "fp-missing-" + Guid.NewGuid().ToString("N"));
            SelfCheckAssert.Equal(FolderPickRules.PickOutcome.Missing,
                FolderPickRules.Decide(missing, Directory.Exists), "a folder that does not exist is reported, not accepted");
        }

        private static void ExistingFolder()
        {
            // The temp directory itself always exists; nothing is created or removed.
            string existing = Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            SelfCheckAssert.Equal(FolderPickRules.PickOutcome.Accepted,
                FolderPickRules.Decide(existing, Directory.Exists), "an existing folder is accepted");
        }

        private static void NullCheckerThrows()
        {
            bool threw = false;
            try
            {
                FolderPickRules.Decide("C:\\anything", null);
            }
            catch (ArgumentNullException)
            {
                threw = true;
            }
            SelfCheckAssert.True(threw, "a null existence check throws ArgumentNullException");
        }
    }
}
#endif

#if SELFCHECK
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using ArisenStudio.Forms.Dialogs;
using ArisenStudio.Forms.Dialogs.Details;
using ArisenStudio.Forms.Tools;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Pure-logic checks for the transfer and game dialogs written by Delaunay (2026-11-27).
    /// The dialogs are constructed but never shown, so no message box opens. Each check restores ToolFormSupport.NonBlockingErrors
    /// in finally. Not compiled or run when written (no Mono on the drafting host).
    /// Owner of the file in the tree: Tanguy (Tests/SelfCheck/**). Copy this file to Tests/SelfCheck/TransferDialogRulesChecks.cs
    /// and register it as described in REQUESTS.md.
    /// </summary>
    internal static class TransferDialogRulesChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("TransferDialog.AskNoHandleYesNoStopsTransfer", AskNoHandleYesNoStopsTransfer));
            cases.Add(new SelfCheckCase("TransferDialog.AskNoHandleOkReturnsCancel", AskNoHandleOkReturnsCancel));
            cases.Add(new SelfCheckCase("GamePatchesDialog.DarkPaletteMatchesOldDesigner", DarkPaletteMatchesOldDesigner));
        }

        private static void AskNoHandleYesNoStopsTransfer()
        {
            bool savedFlag = ToolFormSupport.NonBlockingErrors;
            bool stopped = false;

            try
            {
                // Not non-blocking, so the no-window branch of Ask is the one that runs. The dialog is never shown, so it has no handle.
                ToolFormSupport.NonBlockingErrors = false;

                using (TransferDialog dialog = new TransferDialog())
                {
                    try
                    {
                        _ = dialog.Ask("Overwrite?", "Overwrite mods", MessageBoxButtons.YesNo, MessageBoxIcon.Exclamation);
                    }
                    catch (InvalidOperationException)
                    {
                        stopped = true;
                    }
                }
            }
            finally
            {
                ToolFormSupport.NonBlockingErrors = savedFlag;
            }

            SelfCheckAssert.True(stopped, "a yes/no question with no window must stop the transfer, not answer No (fail-closed)");
            SelfCheckAssert.True(ToolFormSupport.NonBlockingErrors == savedFlag, "NonBlockingErrors must be restored");
        }

        private static void AskNoHandleOkReturnsCancel()
        {
            bool savedFlag = ToolFormSupport.NonBlockingErrors;
            DialogResult answer;

            try
            {
                ToolFormSupport.NonBlockingErrors = false;

                using (TransferDialog dialog = new TransferDialog())
                {
                    answer = dialog.Ask("Saved", "Success", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            finally
            {
                ToolFormSupport.NonBlockingErrors = savedFlag;
            }

            SelfCheckAssert.Equal(DialogResult.Cancel, answer, "a question with no window and no yes/no answer returns Cancel (unchanged from before)");
            SelfCheckAssert.True(ToolFormSupport.NonBlockingErrors == savedFlag, "NonBlockingErrors must be restored");
        }

        private static void DarkPaletteMatchesOldDesigner()
        {
            SelfCheckAssert.Equal(ArisenStudio.Controls.OldDarkSkin.Window, PatchesDialogColours.Background, "patch dialog background is ModDeck carbon ground (#0c0d0f)");
            SelfCheckAssert.Equal(ArisenStudio.Controls.OldDarkSkin.Text, PatchesDialogColours.Foreground, "patch dialog text is ModDeck off-white ink (#f3f2ee)");
        }
    }
}
#endif

#if SELFCHECK
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using ArisenStudio.Forms.Dialogs;
using ArisenStudio.Forms.Tools;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// TransferDialog.Ask under ToolFormSupport.NonBlockingErrors. The dialog is constructed but never shown or loaded, so no
    /// message box can open. Each check restores the flag and Console.Out in finally.
    /// Not compiled or run when written (no Mono on the drafting host).
    /// </summary>
    internal static class TransferAskGateChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("TransferDialog.AskNonBlockingNoticeIsDismissed", AskNonBlockingNoticeIsDismissed));
            cases.Add(new SelfCheckCase("TransferDialog.AskNonBlockingYesNoStopsTransfer", AskNonBlockingYesNoStopsTransfer));
        }

        private static void AskNonBlockingNoticeIsDismissed()
        {
            bool savedFlag = ToolFormSupport.NonBlockingErrors;
            TextWriter savedOut = Console.Out;
            StringWriter writer = new StringWriter();
            DialogResult answer;

            try
            {
                ToolFormSupport.NonBlockingErrors = true;
                Console.SetOut(writer);

                using (TransferDialog dialog = new TransferDialog())
                {
                    answer = dialog.Ask("Saved", "Success", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            finally
            {
                Console.SetOut(savedOut);
                ToolFormSupport.NonBlockingErrors = savedFlag;
            }

            SelfCheckAssert.Equal(DialogResult.OK, answer, "a notice is dismissed with OK in non-blocking mode");
            SelfCheckAssert.Equal("TOOL-NOTICE: Success: Saved", writer.ToString().TrimEnd('\r', '\n'), "one notice line is written");
        }

        private static void AskNonBlockingYesNoStopsTransfer()
        {
            bool savedFlag = ToolFormSupport.NonBlockingErrors;
            TextWriter savedOut = Console.Out;
            bool stopped = false;

            try
            {
                ToolFormSupport.NonBlockingErrors = true;
                Console.SetOut(new StringWriter());

                using (TransferDialog dialog = new TransferDialog())
                {
                    try
                    {
                        dialog.Ask("Overwrite?", "Overwrite mods", MessageBoxButtons.YesNo, MessageBoxIcon.Exclamation);
                    }
                    catch (InvalidOperationException)
                    {
                        stopped = true;
                    }
                }
            }
            finally
            {
                Console.SetOut(savedOut);
                ToolFormSupport.NonBlockingErrors = savedFlag;
            }

            SelfCheckAssert.True(stopped, "a yes/no question must stop the transfer in non-blocking mode, not return an answer");
            SelfCheckAssert.True(ToolFormSupport.NonBlockingErrors == savedFlag, "NonBlockingErrors must be restored");
        }
    }
}
#endif

#if SELFCHECK
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Forms;
using ArisenStudio.Forms.Dialogs;
using ArisenStudio.Forms.Tools;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// TransferDialog.Ask after the transfer was cancelled or the dialog was closed. The dialog is built and never
    /// shown, so no message box can open. Not compiled or run when written (no Mono on the drafting host).
    /// </summary>
    internal static class TransferCancelChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("TransferDialog.AskAfterDisposeIsCanceled", AskAfterDisposeIsCanceled));
            cases.Add(new SelfCheckCase("TransferDialog.AskAfterCancelIsCanceled", AskAfterCancelIsCanceled));
            cases.Add(new SelfCheckCase("TransferDialog.AskWithoutHandleKeepsFallback", AskWithoutHandleKeepsFallback));
        }

        private static void AskAfterDisposeIsCanceled()
        {
            TransferDialog dialog = new TransferDialog();
            dialog.Dispose();

            bool canceled = false;

            try
            {
                _ = dialog.Ask("Back up the original game files?", "Backup files", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            }
            catch (OperationCanceledException)
            {
                canceled = true;
            }

            SelfCheckAssert.True(canceled, "a yes/no question on a closed dialog must stop the transfer, not return No");
        }

        private static void AskAfterCancelIsCanceled()
        {
            using (TransferDialog dialog = new TransferDialog())
            {
                // Cancel is only applied while a transfer is marked as running, so mark it the way TransferFilesAsync does.
                FieldInfo running = typeof(TransferDialog).GetField("_isTransferInProgress", BindingFlags.NonPublic | BindingFlags.Instance);
                MethodInfo cancel = typeof(TransferDialog).GetMethod("ButtonCancel_Click", BindingFlags.NonPublic | BindingFlags.Instance);
                SelfCheckAssert.NotNull(running, "_isTransferInProgress field");
                SelfCheckAssert.NotNull(cancel, "ButtonCancel_Click method");

                running.SetValue(dialog, true);
                cancel.Invoke(dialog, new object[] { dialog, EventArgs.Empty });

                SelfCheckAssert.True(dialog.CancellationToken.IsCancellationRequested, "Cancel must cancel the token");

                bool canceled = false;

                try
                {
                    _ = dialog.Ask("Overwrite mods?", "Overwrite mods", MessageBoxButtons.YesNo, MessageBoxIcon.Exclamation);
                }
                catch (OperationCanceledException)
                {
                    canceled = true;
                }

                SelfCheckAssert.True(canceled, "a question asked after Cancel must stop the transfer, not return No");
            }
        }

        private static void AskWithoutHandleKeepsFallback()
        {
            // Decided 2026-11-28 (Delaunay, board 92): a yes/no question with no window handle must NOT answer No, because
            // callers continue on No (overwrite without backup, keep another mod). It throws InvalidOperationException instead
            // (fail-closed, settled D-24, brief rule "keep fail-closed Ask"). Other button sets still return Cancel.
            // Temporarily clear NonBlockingErrors (--selfcheck sets it true) so the !IsHandleCreated branch is exercised.
            bool saved = ToolFormSupport.NonBlockingErrors;
            ToolFormSupport.NonBlockingErrors = false;
            bool stopped = false;
            try
            {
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

                SelfCheckAssert.True(stopped, "no handle and a yes/no question: the transfer must stop, not answer No (fail-closed)");
            }
            finally
            {
                ToolFormSupport.NonBlockingErrors = saved;
            }
        }
    }
}
#endif

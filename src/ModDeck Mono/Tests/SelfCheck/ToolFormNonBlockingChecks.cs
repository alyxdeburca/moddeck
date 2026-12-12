#if SELFCHECK
using System;
using System.Collections.Generic;
using System.IO;
using ArisenStudio.Forms.Tools;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Pure checks of the ToolFormSupport non-blocking flag. Each check sets NonBlockingErrors itself, captures Console output,
    /// and restores both the flag and Console.Out in finally. No dialog is shown: the non-blocking branches return before MessageBox.Show.
    /// If a regression ignored the flag, the check would open a modal box; the runner timeout is the backstop.
    /// Not compiled or run when written (no Mono on the drafting host).
    /// </summary>
    internal static class ToolFormNonBlockingChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("ToolFormSupport.ShowErrorNonBlocking", ShowErrorNonBlocking));
            cases.Add(new SelfCheckCase("ToolFormSupport.ShowInfoNonBlocking", ShowInfoNonBlocking));
            cases.Add(new SelfCheckCase("ToolFormSupport.ConfirmNonBlockingDeclines", ConfirmNonBlockingDeclines));
            cases.Add(new SelfCheckCase("ToolFormSupport.NonBlockingFlagRestoredOnThrow", NonBlockingFlagRestoredOnThrow));
        }

        /// <summary>
        /// Run body with NonBlockingErrors set to value, restoring the previous value even when body throws.
        /// </summary>
        private static void WithFlag(bool value, Action body)
        {
            bool saved = ToolFormSupport.NonBlockingErrors;

            try
            {
                ToolFormSupport.NonBlockingErrors = value;
                body();
            }
            finally
            {
                ToolFormSupport.NonBlockingErrors = saved;
            }
        }

        /// <summary>
        /// Run body with Console.Out redirected to a string, and return what it wrote (line endings trimmed).
        /// </summary>
        private static string Capture(Action body)
        {
            TextWriter saved = Console.Out;
            StringWriter writer = new StringWriter();

            try
            {
                Console.SetOut(writer);
                body();
            }
            finally
            {
                Console.SetOut(saved);
            }

            return writer.ToString().TrimEnd('\r', '\n');
        }

        private static void ShowErrorNonBlocking()
        {
            WithFlag(true, () =>
            {
                string output = Capture(() => ToolFormSupport.ShowError(null, "Title", "Message"));
                SelfCheckAssert.Equal("TOOL-NOTICE: Title: Message", output, "ShowError in non-blocking mode writes one notice line");
            });
        }

        private static void ShowInfoNonBlocking()
        {
            WithFlag(true, () =>
            {
                string output = Capture(() => ToolFormSupport.ShowInfo(null, "Success", "Saved"));
                SelfCheckAssert.Equal("TOOL-NOTICE: Success: Saved", output, "ShowInfo in non-blocking mode writes one notice line");
            });
        }

        private static void ConfirmNonBlockingDeclines()
        {
            WithFlag(true, () =>
            {
                bool answer = true;
                string output = Capture(() => answer = ToolFormSupport.Confirm(null, "Confirm Delete", "Delete it?"));
                SelfCheckAssert.True(!answer, "Confirm in non-blocking mode must return false (do not proceed)");
                SelfCheckAssert.Equal("TOOL-NOTICE: Confirm Delete: Delete it? [answered no]", output, "Confirm in non-blocking mode writes one notice line");
            });
        }

        private static void NonBlockingFlagRestoredOnThrow()
        {
            bool before = ToolFormSupport.NonBlockingErrors;
            bool thrown = false;

            try
            {
                WithFlag(!before, () => { throw new SelfCheckFailure("forced inside WithFlag"); });
            }
            catch (SelfCheckFailure)
            {
                thrown = true;
            }

            SelfCheckAssert.True(thrown, "the forced failure must reach the caller");
            SelfCheckAssert.Equal(before, ToolFormSupport.NonBlockingErrors, "NonBlockingErrors must be restored after a throw");
        }
    }
}
#endif

#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for the pure parts of the crash prompt (Services/Extra/CrashReportPrompt.cs). Offline: no window,
    /// no process, no network. The prompt must never carry the exception message or the stack trace.
    /// Registration: add <c>CrashReportPromptChecks.AddTo(cases);</c> to SelfCheckRunner.Run after
    /// TransferDialogChecks.AddTo, and add <c>Tests\SelfCheck\CrashReportPromptChecks.cs</c> to the csproj.
    /// </summary>
    internal static class CrashReportPromptChecks
    {
        private const string SecretMessage = "secret-msg-7731";

        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("CrashReportPrompt.TypeName.Null", TypeNameNull));
            cases.Add(new SelfCheckCase("CrashReportPrompt.TypeName.ExceptionTypeOnly", TypeNameExceptionTypeOnly));
            cases.Add(new SelfCheckCase("CrashReportPrompt.TypeName.NonException", TypeNameNonException));
            cases.Add(new SelfCheckCase("CrashReportPrompt.PromptText.NoMessage", PromptTextNoMessage));
            cases.Add(new SelfCheckCase("CrashReportPrompt.PromptText.NullType", PromptTextNullType));
            cases.Add(new SelfCheckCase("CrashReportPrompt.PromptText.NoStackTrace", PromptTextNoStackTrace));
            cases.Add(new SelfCheckCase("CrashReportPrompt.Decide.SmokeExitsWithoutDialog", DecideSmoke));
            cases.Add(new SelfCheckCase("CrashReportPrompt.Decide.OtherThreadKeepsMessage", DecideOtherThread));
            cases.Add(new SelfCheckCase("CrashReportPrompt.Decide.UiThreadOffersReport", DecideUiThread));
        }

        private static void TypeNameNull()
        {
            SelfCheckAssert.True(CrashReportPrompt.TypeName(null) == null, "TypeName(null) should be null");
        }

        private static void TypeNameExceptionTypeOnly()
        {
            string name = CrashReportPrompt.TypeName(new InvalidOperationException(SecretMessage));
            SelfCheckAssert.Equal("System.InvalidOperationException", name, "TypeName of an exception");
        }

        private static void TypeNameNonException()
        {
            SelfCheckAssert.Equal("System.String", CrashReportPrompt.TypeName("text"), "TypeName of a string");
        }

        private static void PromptTextNoMessage()
        {
            string text = CrashReportPrompt.PromptText(CrashReportPrompt.TypeName(new InvalidOperationException(SecretMessage)));
            SelfCheckAssert.True(text.IndexOf(SecretMessage, StringComparison.Ordinal) < 0, "prompt text must not carry the exception message");
            SelfCheckAssert.True(text.IndexOf("System.InvalidOperationException", StringComparison.Ordinal) >= 0, "prompt text should name the type");
        }

        private static void PromptTextNullType()
        {
            string text = CrashReportPrompt.PromptText(null);
            SelfCheckAssert.True(text.StartsWith("An error occurred.\n\n", StringComparison.Ordinal), "prompt text with no type");
        }

        private static void PromptTextNoStackTrace()
        {
            // A thrown exception has a stack trace. The prompt built from it must carry none of it.
            Exception thrown = null;
            try
            {
                throw new InvalidOperationException(SecretMessage);
            }
            catch (Exception caught)
            {
                thrown = caught;
            }

            string text = CrashReportPrompt.PromptText(CrashReportPrompt.TypeName(thrown));
            SelfCheckAssert.True(text.IndexOf("   at ", StringComparison.Ordinal) < 0, "prompt text must not carry a stack frame");
            SelfCheckAssert.True(text.IndexOf("CrashReportPromptChecks", StringComparison.Ordinal) < 0, "prompt text must not name a method");
        }

        private static void DecideSmoke()
        {
            SelfCheckAssert.Equal(CrashPromptAction.ExitOnly, CrashReportPrompt.Decide(true, true), "smoke on the UI thread");
            SelfCheckAssert.Equal(CrashPromptAction.ExitOnly, CrashReportPrompt.Decide(true, false), "smoke on another thread");
        }

        private static void DecideOtherThread()
        {
            SelfCheckAssert.Equal(CrashPromptAction.MessageOnly, CrashReportPrompt.Decide(false, false), "normal run, other thread");
        }

        private static void DecideUiThread()
        {
            SelfCheckAssert.Equal(CrashPromptAction.OfferReport, CrashReportPrompt.Decide(false, true), "normal run, UI thread");
        }
    }
}
#endif

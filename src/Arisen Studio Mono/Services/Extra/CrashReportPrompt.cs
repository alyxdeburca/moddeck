using System;

namespace ArisenStudio.Services.Extra
{
    /// <summary>What the unhandled-exception handler does after an exception.</summary>
    public enum CrashPromptAction
    {
        /// <summary>Smoke or self-check run: exit with code 1 and show nothing.</summary>
        ExitOnly,

        /// <summary>Not the UI thread: show the plain OK box, as the port does today. No report offer.</summary>
        MessageOnly,

        /// <summary>UI thread, normal run: show the Yes/No prompt. Yes opens the report window.</summary>
        OfferReport
    }

    /// <summary>
    /// Pure text and decision rules for the crash prompt that the port shows after an unhandled exception. Old app:
    /// Program.cs:104-121 (Yes/No prompt; Yes opens the bug report window). It reads no console, file, network or
    /// window, and never starts a process. The prompt names the exception type only: it never shows or sends the
    /// exception message or the stack trace. Used by Program.Fatal.
    /// </summary>
    public static class CrashReportPrompt
    {
        /// <summary>Title of the prompt. Old app: Program.cs:18.</summary>
        public const string Title = "ModDeck Thread Exception";

        /// <summary>Second paragraph of the prompt. Old app: Program.cs:17.</summary>
        public const string Question = "If this issue continues, you can submit a bug report using our automatic tracker. Would you like to do this now?";

        /// <summary>
        /// Full type name of the exception, for example "System.InvalidOperationException". Only the type is read; the
        /// message, the stack trace and the data are never read.
        /// </summary>
        /// <param name="exception">The exception or the unhandled object. May be null.</param>
        /// <returns>The type name, or null when <paramref name="exception" /> is null.</returns>
        public static string TypeName(object exception)
        {
            if (exception == null)
            {
                return null;
            }

            Type type = exception.GetType();
            return string.IsNullOrEmpty(type.FullName) ? type.Name : type.FullName;
        }

        /// <summary>
        /// Text of the prompt body. It names the type and never the message. With no type it says only that an error
        /// occurred.
        /// </summary>
        /// <param name="typeName">Type name from <see cref="TypeName" />, or null or empty.</param>
        /// <returns>The prompt body. Never null.</returns>
        public static string PromptText(string typeName)
        {
            string head = string.IsNullOrEmpty(typeName)
                ? "An error occurred."
                : "An error occurred (" + typeName + ").";
            return head + "\n\n" + Question;
        }

        /// <summary>
        /// Chooses what Program.Fatal does. A smoke or self-check run always exits and never shows a dialog. A report
        /// offer needs the UI thread, because a window cannot be shown safely from another thread; any other thread
        /// keeps the plain message box.
        /// </summary>
        /// <param name="smokeRun">True in --smoke, --page, --form and --selfcheck runs.</param>
        /// <param name="onUiThread">True when the exception was raised on the thread that created the main window.</param>
        /// <returns>The action to take.</returns>
        public static CrashPromptAction Decide(bool smokeRun, bool onUiThread)
        {
            if (smokeRun)
            {
                return CrashPromptAction.ExitOnly;
            }

            return onUiThread ? CrashPromptAction.OfferReport : CrashPromptAction.MessageOnly;
        }
    }
}

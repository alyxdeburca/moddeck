using System.Globalization;

namespace ArisenStudio.Shell.Wiring
{
    /// <summary>
    /// Text for the Xbox 360 trainer list failing to load. Pure: no form, no ResourceManager and no console, so the
    /// self-checks can pin it. Old GameTrainersDialog.cs:95 shows a modal error box with <see cref="ModalTemplate" /> and the
    /// localised ERROR caption, then closes (GameTrainersDialog.cs:96). The port raises LoadFailed from OnLoad
    /// (Forms/Dialogs/Details/GameTrainersDialog.cs:202), and DialogLauncher shows the box and keeps the status line.
    /// The modal wording is not in Localization/EnglishKeyTable.g.cs, so it stays English; only the caption is looked up.
    /// Nothing here was compiled or run.
    /// </summary>
    internal static class TrainerLoadErrorText
    {
        /// <summary>Old modal body (GameTrainersDialog.cs:95). The {0} is the exception message.</summary>
        public const string ModalTemplate = "Unable to load game trainers. Error: {0}";

        /// <summary>The status line text the port already used (DialogLauncher.cs:302 before the change). The {0} is the exception message.</summary>
        public const string StatusTemplate = "Could not load the trainers: {0}";

        /// <summary>Localisation key for the modal caption. The old code used Language.GetString("ERROR") (GameTrainersDialog.cs:95).</summary>
        public const string CaptionKey = "ERROR";

        /// <summary>English caption used when no translation is loaded.</summary>
        public const string CaptionFallback = "Error";

        /// <summary>The modal body for an exception message. A null message is written as empty text.</summary>
        public static string Modal(string exceptionMessage)
        {
            // D-71: the body comes from the saved language; the English text is the fallback (en_US has no such key).
            return Fill(ArisenStudio.Localization.DialogText.Get(null, "TRAINER_LOAD_ERROR", "Unable to load game trainers. Error: {0}"), exceptionMessage);
        }

        /// <summary>The status line text for an exception message. A null message is written as empty text.</summary>
        public static string Status(string exceptionMessage)
        {
            return Fill(StatusTemplate, exceptionMessage);
        }

        private static string Fill(string template, string exceptionMessage)
        {
            // The message is an argument, not part of the template, so braces inside the message are written as they are.
            return string.Format(CultureInfo.InvariantCulture, template, exceptionMessage ?? string.Empty);
        }
    }
}

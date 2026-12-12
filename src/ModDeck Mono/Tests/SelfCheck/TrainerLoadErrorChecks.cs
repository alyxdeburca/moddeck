#if SELFCHECK
using System.Collections.Generic;
using ArisenStudio.Localization;
using ArisenStudio.Shell.Wiring;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for the pure part of the trainer load-failure text (<see cref="TrainerLoadErrorText" />) and the caption
    /// lookup. Nothing here shows a dialog or a message box. The wiring from GameTrainersDialog.LoadFailed to
    /// DialogLauncher is not checked. Nothing here was compiled or run.
    /// Registration: add <c>TrainerLoadErrorChecks.AddTo(cases);</c> to SelfCheckRunner.Run after
    /// <c>FakeServerPs3ControlChecks.AddTo(cases);</c>, and add <c>Tests\SelfCheck\TrainerLoadErrorChecks.cs</c> to the csproj.
    /// </summary>
    internal static class TrainerLoadErrorChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("TrainerLoadError.Modal.Wording", ModalWording));
            cases.Add(new SelfCheckCase("TrainerLoadError.Modal.NullMessage", ModalNullMessage));
            cases.Add(new SelfCheckCase("TrainerLoadError.Modal.BracesInMessage", ModalBracesInMessage));
            cases.Add(new SelfCheckCase("TrainerLoadError.Status.Wording", StatusWording));
            cases.Add(new SelfCheckCase("TrainerLoadError.Caption.EnglishFallback", CaptionEnglishFallback));
        }

        private static void ModalWording()
        {
            SelfCheckAssert.Equal("Unable to load game trainers. Error: Boom", TrainerLoadErrorText.Modal("Boom"), "modal text");
        }

        private static void ModalNullMessage()
        {
            SelfCheckAssert.Equal("Unable to load game trainers. Error: ", TrainerLoadErrorText.Modal(null), "modal text with a null message");
        }

        private static void ModalBracesInMessage()
        {
            SelfCheckAssert.Equal("Unable to load game trainers. Error: {0} {1}", TrainerLoadErrorText.Modal("{0} {1}"), "braces in the message are written as given");
        }

        private static void StatusWording()
        {
            SelfCheckAssert.Equal("Could not load the trainers: Boom", TrainerLoadErrorText.Status("Boom"), "status text");
        }

        private static void CaptionEnglishFallback()
        {
            // Relies on the empty ResourceText dictionary that every check starts from (see IntegrationChecks.WithDictionary).
            SelfCheckAssert.Equal("Error", AliasedText.Get(TrainerLoadErrorText.CaptionKey, TrainerLoadErrorText.CaptionFallback), "caption with no translation loaded");
        }
    }
}
#endif

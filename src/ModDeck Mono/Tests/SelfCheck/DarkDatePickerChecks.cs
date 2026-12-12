#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Controls;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Offline checks for DarkDatePickerRules (Controls/DarkDatePicker.cs): the text of the date filter field and the parse of typed
    /// dates. The format is the old MM/dd/yyyy and an unchecked field shows the null prompt "Select...". Pure: no controls.
    /// Registration: <c>DarkDatePickerChecks.AddTo(cases);</c> in SelfCheckRunner.Run, and the Compile line in the csproj (grant 20).
    /// </summary>
    internal static class DarkDatePickerChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("DarkDatePicker.Display.CheckedShowsMonthDayYear", DisplayCheckedShowsMonthDayYear));
            cases.Add(new SelfCheckCase("DarkDatePicker.Display.UncheckedShowsNullPrompt", DisplayUncheckedShowsNullPrompt));
            cases.Add(new SelfCheckCase("DarkDatePicker.Display.PadsMonthAndDay", DisplayPadsMonthAndDay));
            cases.Add(new SelfCheckCase("DarkDatePicker.TryParse.AcceptsDisplayFormat", TryParseAcceptsDisplayFormat));
            cases.Add(new SelfCheckCase("DarkDatePicker.TryParse.RefusesDayFirst", TryParseRefusesDayFirst));
            cases.Add(new SelfCheckCase("DarkDatePicker.TryParse.RefusesEmptyAndNonDate", TryParseRefusesEmptyAndNonDate));
        }

        private static void DisplayCheckedShowsMonthDayYear()
        {
            // Rule: a checked field shows the date as MM/dd/yyyy (the old DisplayFormat).
            SelfCheckAssert.Equal("11/28/2026", DarkDatePickerRules.Display(true, new DateTime(2026, 11, 28)), "checked date is MM/dd/yyyy");
        }

        private static void DisplayUncheckedShowsNullPrompt()
        {
            // Rule: an unchecked field shows "Select..." whatever the date is (the old NullValuePrompt).
            SelfCheckAssert.Equal("Select...", DarkDatePickerRules.Display(false, new DateTime(2026, 11, 28)), "unchecked shows the null prompt");
        }

        private static void DisplayPadsMonthAndDay()
        {
            // Rule: single-digit month and day are padded to two digits.
            SelfCheckAssert.Equal("03/07/2026", DarkDatePickerRules.Display(true, new DateTime(2026, 3, 7)), "month and day are padded");
        }

        private static void TryParseAcceptsDisplayFormat()
        {
            // Rule: text in MM/dd/yyyy reads back to the same date.
            DateTime parsed;
            bool ok = DarkDatePickerRules.TryParse("11/28/2026", out parsed);
            SelfCheckAssert.True(ok && parsed == new DateTime(2026, 11, 28), "MM/dd/yyyy reads back");
        }

        private static void TryParseRefusesDayFirst()
        {
            // Rule: day-first text is refused (31 is not a month), so nothing is set.
            DateTime parsed;
            SelfCheckAssert.True(!DarkDatePickerRules.TryParse("31/12/2026", out parsed), "day-first text is refused");
        }

        private static void TryParseRefusesEmptyAndNonDate()
        {
            // Rule: empty text and text that is not a date are refused.
            DateTime parsed;
            SelfCheckAssert.True(!DarkDatePickerRules.TryParse("", out parsed), "empty text is refused");
            SelfCheckAssert.True(!DarkDatePickerRules.TryParse("Select...", out parsed), "the null prompt is not a date");
        }
    }
}
#endif

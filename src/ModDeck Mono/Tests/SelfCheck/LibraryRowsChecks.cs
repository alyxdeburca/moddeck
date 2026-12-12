#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Forms.Pages.Library;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Offline checks for LibraryRowsRule.Usable (Forms/Pages/Library/LibrarySupport.cs), the rule the library page applies to a data
    /// source answer: a null answer (offline, settings not loaded) gives no rows, a null entry is skipped, the order is kept.
    /// Pure: no controls, no network. Not compiled or run when written.
    /// Registration: <c>LibraryRowsChecks.AddTo(cases);</c> in SelfCheckRunner.Run, and
    /// <c>Tests\SelfCheck\LibraryRowsChecks.cs</c> as a Compile line in the csproj (see REQUESTS.md, Bonnard).
    /// </summary>
    internal static class LibraryRowsChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("LibraryRows.Usable.NullAnswerGivesNoRows", NullAnswerGivesNoRows));
            cases.Add(new SelfCheckCase("LibraryRows.Usable.EmptyAnswerGivesNoRows", EmptyAnswerGivesNoRows));
            cases.Add(new SelfCheckCase("LibraryRows.Usable.NullEntriesSkipped", NullEntriesSkipped));
            cases.Add(new SelfCheckCase("LibraryRows.Usable.OrderKept", OrderKept));
        }

        private static LibraryRowInfo Row(string key)
        {
            return new LibraryRowInfo { Key = key };
        }

        private static void NullAnswerGivesNoRows()
        {
            // Rule: data source returned null (offline, nothing loaded): zero rows, no exception.
            SelfCheckAssert.Equal("0", LibraryRowsRule.Usable(null).Count.ToString(), "null answer shows no rows");
        }

        private static void EmptyAnswerGivesNoRows()
        {
            // Rule: an empty list stays empty.
            SelfCheckAssert.Equal("0", LibraryRowsRule.Usable(new List<LibraryRowInfo>()).Count.ToString(), "empty answer shows no rows");
        }

        private static void NullEntriesSkipped()
        {
            // Rule: null entries are dropped; the two real rows remain.
            List<LibraryRowInfo> loaded = new List<LibraryRowInfo> { Row("a"), null, Row("b"), null };
            SelfCheckAssert.Equal("2", LibraryRowsRule.Usable(loaded).Count.ToString(), "null entries are skipped");
        }

        private static void OrderKept()
        {
            // Rule: the order of the answer is kept (the grid shows the database order).
            List<LibraryRowInfo> loaded = new List<LibraryRowInfo> { Row("a"), null, Row("b") };
            List<LibraryRowInfo> rows = LibraryRowsRule.Usable(loaded);
            string keys = rows[0].Key + "," + rows[1].Key;
            SelfCheckAssert.Equal("a,b", keys, "order of the rows is kept");
        }
    }
}
#endif

#if SELFCHECK
using System.Collections.Generic;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Pure round-trip checks for the port's own launch.ini parser (Services/Extra/LaunchIniFile.cs). They use no library and
    /// no file. The old editor (Forms/Tools/XBOX/DashlaunchEditor.cs) kept values in a dictionary: a duplicate key was
    /// overwritten (the last one won) and comment lines were not kept. The port keeps both duplicates and the comments, and
    /// these checks pin that behaviour so a change shows up.
    /// Registration: add <c>LaunchIniRoundTripChecks.AddTo(cases);</c> to SelfCheckRunner.Run, and add
    /// <c>Tests\SelfCheck\LaunchIniRoundTripChecks.cs</c> to the csproj (coordinator, REQUESTS.md).
    /// </summary>
    internal static class LaunchIniRoundTripChecks
    {
        private const string Sample =
            "; Dashlaunch test file\n" +
            "[Settings]\n" +
            "; live block switch\n" +
            "liveblock = 1 ; on\n" +
            "livestrong=0\n" +
            "\n" +
            "[Other]\n" +
            "key=a=b\n";

        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("LaunchIni.RoundTrip.IsStable", RoundTripIsStable));
            cases.Add(new SelfCheckCase("LaunchIni.Values.TrailingCommentStripped", TrailingCommentStripped));
            cases.Add(new SelfCheckCase("LaunchIni.Values.EqualsSignKeptInValue", EqualsSignKeptInValue));
            cases.Add(new SelfCheckCase("LaunchIni.Comments.KeptAboveEntry", CommentsKept));
            cases.Add(new SelfCheckCase("LaunchIni.Duplicates.BothKept", DuplicatesBothKept));
        }

        private static void RoundTripIsStable()
        {
            string first = LaunchIniFile.Parse(Sample).ToText();
            string second = LaunchIniFile.Parse(first).ToText();
            SelfCheckAssert.Equal(first, second, "ToText of a parsed text is stable when parsed again");
        }

        private static void TrailingCommentStripped()
        {
            LaunchIniFile file = LaunchIniFile.Parse(Sample);
            SelfCheckAssert.Equal("1", file.Get("Settings", "liveblock"), "the ' ; on' trailing comment is not part of the value");
        }

        private static void EqualsSignKeptInValue()
        {
            LaunchIniFile file = LaunchIniFile.Parse(Sample);
            SelfCheckAssert.Equal("a=b", file.Get("Other", "key"), "only the first '=' splits key and value");
        }

        private static void CommentsKept()
        {
            string text = LaunchIniFile.Parse(Sample).ToText();
            SelfCheckAssert.True(text.Contains("; live block switch"), "a comment above an entry is written back");
            SelfCheckAssert.True(text.Contains("; Dashlaunch test file"), "a comment at the top of the file is kept");
        }

        private static void DuplicatesBothKept()
        {
            LaunchIniFile file = LaunchIniFile.Parse("[Settings]\nkey=1\nkey=2\n");
            SelfCheckAssert.Equal(2, file.GetKeys("Settings").Count, "a duplicate key is kept as a second entry (the old dictionary kept only the last)");
        }
    }
}
#endif

#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Runtime;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Pins the three tooltip texts to the wording in the old app's Designer files, byte for byte, including the
    /// "\r\n" line breaks. Pure string comparisons: no form is created, nothing is shown or launched.
    /// Registration: add <c>TooltipTextChecks.AddTo(cases);</c> to SelfCheckRunner.Run, and add
    /// <c>Tests\SelfCheck\TooltipTextChecks.cs</c> and <c>Runtime\TooltipTexts.cs</c> to the csproj.
    /// </summary>
    internal static class TooltipTextChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("Tooltips.ForceInstallWordingPinned", ForceInstallWordingPinned));
            cases.Add(new SelfCheckCase("Tooltips.DashlaunchLiveBlockWordingPinned", DashlaunchLiveBlockWordingPinned));
            cases.Add(new SelfCheckCase("Tooltips.ImgurWordingPinnedToOldText", ImgurWordingPinnedToOldText));
            cases.Add(new SelfCheckCase("Tooltips.LineBreaksAreCrLf", LineBreaksAreCrLf));
        }

        // Old MainWindow.Designer.cs:6264-6265.
        private static void ForceInstallWordingPinned()
        {
            SelfCheckAssert.Equal(
                "Warning: You may have issues trying to use mods that aren't supported by the game\r\n\r\nUse at your own risk!",
                TooltipTexts.ForceInstallUnsupportedRegions,
                "force-install tooltip");
        }

        // Old Forms/Tools/XBOX/DashlaunchEditor.Designer.cs:114-115.
        private static void DashlaunchLiveBlockWordingPinned()
        {
            SelfCheckAssert.Equal(
                "if set to true, this will block the console from resolving LIVE related dns\r\nif not set this value will be TRUE",
                TooltipTexts.DashlaunchLiveBlock,
                "Dashlaunch LIVE block tooltip");
        }

        // Old Forms/Tools/PS3|XBOX/TakeScreenshot.Designer.cs:182-183.
        private static void ImgurWordingPinnedToOldText()
        {
            SelfCheckAssert.Equal(
                "if set to true, this will block the console from resolving LIVE related dns\r\nif not set this value will be TRUE",
                TooltipTexts.ScreenshotUploadToImgur,
                "Upload to Imgur tooltip");
        }

        private static void LineBreaksAreCrLf()
        {
            SelfCheckAssert.True(TooltipTexts.ForceInstallUnsupportedRegions.Contains("\r\n\r\n"),
                "force-install tooltip keeps its blank line");
            SelfCheckAssert.True(TooltipTexts.DashlaunchLiveBlock.Contains("\r\n"), "Dashlaunch tooltip keeps its CRLF");
            SelfCheckAssert.True(TooltipTexts.ScreenshotUploadToImgur.Contains("\r\n"), "Imgur tooltip keeps its CRLF");
        }
    }
}
#endif

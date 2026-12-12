#if SELFCHECK
using System;
using System.Collections.Generic;
using System.Windows.Forms;
using ArisenStudio.Forms.Dialogs.Details;
using ArisenStudio.Models.GameData.PS3;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Checks that the Game Cheats dialog does not connect to the console when it opens, and that the Connect Console
    /// button starts the connection exactly once per click. The ConnectConsole delegate is a counter, so no profile
    /// picker, socket or webMAN request is made. GameItem.File is empty, so GetGameCheatsPS3 returns before any request.
    /// OnLoad is run through SelfCheckReflect without showing the form.
    /// </summary>
    internal static class GameCheatsConnectChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("GameCheatsConnect.OpenDoesNotConnect", OpenDoesNotConnect));
            cases.Add(new SelfCheckCase("GameCheatsConnect.ClickConnectsOnce", ClickConnectsOnce));
            cases.Add(new SelfCheckCase("GameCheatsConnect.NoDelegateDisablesButton", NoDelegateDisablesButton));
            cases.Add(new SelfCheckCase("GameCheatsConnect.NoRequestWithoutFile", NoRequestWithoutFile));
        }

        private static GameItemData Game()
        {
            return new GameItemData
            {
                File = string.Empty,
                Game = "Sample Game",
                Version = "1.00",
                Region = "USA"
            };
        }

        private static Button ConnectButton(GameCheatsDialog dialog)
        {
            return SelfCheckReflect.GetField<Button>(dialog, "_buttonConnect");
        }

        private static void OpenDoesNotConnect()
        {
            int[] calls = { 0 };
            using (GameCheatsDialog dialog = new GameCheatsDialog { GameItem = Game(), ConnectConsole = () => calls[0]++ })
            {
                SelfCheckReflect.Call(dialog, "OnLoad", EventArgs.Empty);
                SelfCheckAssert.Equal(0, calls[0], "opening the dialog must not call ConnectConsole");
                SelfCheckAssert.Equal("Connect Console", ConnectButton(dialog).Text, "Connect button text");
            }
        }

        private static void ClickConnectsOnce()
        {
            int[] calls = { 0 };
            using (GameCheatsDialog dialog = new GameCheatsDialog { GameItem = Game(), ConnectConsole = () => calls[0]++ })
            {
                SelfCheckReflect.Call(dialog, "OnLoad", EventArgs.Empty);
                SelfCheckAssert.Equal(0, calls[0], "no call before the click");

                SelfCheckReflect.RaiseClick(ConnectButton(dialog));
                SelfCheckAssert.Equal(1, calls[0], "one click calls ConnectConsole exactly once");
            }
        }

        private static void NoDelegateDisablesButton()
        {
            using (GameCheatsDialog dialog = new GameCheatsDialog { GameItem = Game() })
            {
                SelfCheckReflect.Call(dialog, "OnLoad", EventArgs.Empty);
                SelfCheckAssert.True(!ConnectButton(dialog).Enabled, "Connect is disabled when no ConnectConsole is set");
                SelfCheckReflect.RaiseClick(ConnectButton(dialog));
            }
        }

        private static void NoRequestWithoutFile()
        {
            using (GameCheatsDialog dialog = new GameCheatsDialog { GameItem = Game() })
            {
                var task = dialog.GetGameCheatsPS3(string.Empty);
                SelfCheckAssert.True(task.IsCompleted, "an empty file name completes without a request");
            }
        }
    }
}
#endif

#if SELFCHECK
using System.Collections.Generic;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// In-memory checks for StatusTexts. Each expected value is the old MainWindow literal named in the helper comment, so a
    /// pass means the text matches the old app's text. No dialog, no file, no network. Not compiled or run when written.
    /// Registration: add <c>StatusTextChecks.AddTo(cases);</c> inside the SELFCHECK block of SelfCheckRunner.Run, and add
    /// <c>Tests\SelfCheck\StatusTextChecks.cs</c> to the csproj.
    /// </summary>
    internal static class StatusTextChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("StatusText.ConnectingTo.OldFormat", ConnectingToOldFormat));
            cases.Add(new SelfCheckCase("StatusText.ConnectingTo.NullName", ConnectingToNullName));
            cases.Add(new SelfCheckCase("StatusText.Connect.OldDoublePeriod", ConnectOldDoublePeriod));
            cases.Add(new SelfCheckCase("StatusText.Connect.UnableToConnect", UnableToConnectText));
            cases.Add(new SelfCheckCase("StatusText.Disconnect.Texts", DisconnectTexts));
            cases.Add(new SelfCheckCase("StatusText.LogFile.NoErrorDetail", LogFileNoDetail));
            cases.Add(new SelfCheckCase("StatusText.Settings.LoadFailed.ErrorColon", SettingsLoadFailedText));
            cases.Add(new SelfCheckCase("StatusText.WebMan.BusyAndDone", WebManBusyAndDone));
            cases.Add(new SelfCheckCase("StatusText.WebMan.Unmount.NoFinalPeriod", WebManUnmountNoPeriod));
            cases.Add(new SelfCheckCase("StatusText.WebMan.UnknownKind.Null", WebManUnknownKind));
            cases.Add(new SelfCheckCase("StatusText.WebMan.Notify.Texts", NotifyTexts));
            cases.Add(new SelfCheckCase("StatusText.Localised.UsesTheResourceText", LocalisedUsesResourceText));
            cases.Add(new SelfCheckCase("StatusText.Localised.NullFallsBackToEnglish", LocalisedNullFallsBack));
        }

        private static void LocalisedUsesResourceText()
        {
            // The en_US values: CONNECTING_TO_CONSOLE "Connecting to: {0}", SUCCESS_CONNECTED "Successfully connected to console."
            SelfCheckAssert.Equal("Connecting to: Bob (192.168.0.2)", StatusTexts.ConnectingTo("Connecting to: {0}", "Bob", "192.168.0.2"), "ConnectingTo template");
            SelfCheckAssert.Equal("Conectando a: Bob (10.0.0.1)", StatusTexts.ConnectingTo("Conectando a: {0}", "Bob", "10.0.0.1"), "ConnectingTo other language");
            SelfCheckAssert.Equal("Successfully connected to console..", StatusTexts.ConnectSucceeded("Successfully connected to console."), "ConnectSucceeded keeps the old double period");
            SelfCheckAssert.Equal("Desconectado.", StatusTexts.Disconnected("Desconectado."), "Disconnected localised");
            SelfCheckAssert.Equal("Unable to load application settings data. Erro: boom", StatusTexts.SettingsLoadFailed("Erro", "boom"), "SettingsLoadFailed localised word");
        }

        private static void LocalisedNullFallsBack()
        {
            SelfCheckAssert.Equal("Connecting to: Bob (192.168.0.2)", StatusTexts.ConnectingTo(null, "Bob", "192.168.0.2"), "ConnectingTo null template");
            SelfCheckAssert.Equal("Successfully connected to console..", StatusTexts.ConnectSucceeded(null), "ConnectSucceeded null");
            SelfCheckAssert.Equal("Disconnecting from console.", StatusTexts.Disconnecting(null), "Disconnecting null");
            SelfCheckAssert.Equal("Unable to load application settings data. Error: boom", StatusTexts.SettingsLoadFailed(null, "boom"), "SettingsLoadFailed null word");
        }

        private static void ConnectingToOldFormat()
        {
            SelfCheckAssert.Equal("Connecting to: Bob (192.168.0.2)", StatusTexts.ConnectingTo("Bob", "192.168.0.2"), "ConnectingTo");
        }

        private static void ConnectingToNullName()
        {
            SelfCheckAssert.Equal("Connecting to:  (192.168.0.2)", StatusTexts.ConnectingTo(null, "192.168.0.2"), "ConnectingTo null name");
        }

        private static void ConnectOldDoublePeriod()
        {
            SelfCheckAssert.Equal("Successfully connected to console..", StatusTexts.ConnectSucceeded(), "ConnectSucceeded");
        }

        private static void UnableToConnectText()
        {
            SelfCheckAssert.Equal("Unable to connect to console.", StatusTexts.UnableToConnect(), "UnableToConnect");
        }

        private static void DisconnectTexts()
        {
            SelfCheckAssert.Equal("Disconnecting from console.", StatusTexts.Disconnecting(), "Disconnecting");
            SelfCheckAssert.Equal("Successfully disconnected from console.", StatusTexts.Disconnected(), "Disconnected");
        }

        private static void LogFileNoDetail()
        {
            SelfCheckAssert.Equal("Failed to open Log file...", StatusTexts.LogFileOpenFailed(), "LogFileOpenFailed");
        }

        private static void SettingsLoadFailedText()
        {
            SelfCheckAssert.Equal("Unable to load application settings data. Error: boom", StatusTexts.SettingsLoadFailed("boom"), "SettingsLoadFailed");
        }

        private static void WebManBusyAndDone()
        {
            string[][] expected = new string[][]
            {
                new string[] { "Shutdown", "webMAN Commands - Shutting Down Console...", "webMAN Commands - Successfully Shutdown Console." },
                new string[] { "Restart", "webMAN Commands - Restarting Console...", "webMAN Commands - Successfully Restarted Console." },
                new string[] { "SoftReboot", "webMAN Commands - Soft Rebooting Console...", "webMAN Commands - Successfully Soft Rebooted Console." },
                new string[] { "HardReboot", "webMAN Commands - Hard Rebooting Console...", "webMAN Commands - Successfully Hard Rebooted Console." },
                new string[] { "QuickReboot", "webMAN Commands - Quick Rebooting Console...", "webMAN Commands - Successfully Quick Rebooted Console." },
                new string[] { "OpenGameLauncher", "webMAN Commands - Opening Game Launcher...", "webMAN Commands - Successfully Opened Game Launcher." },
                new string[] { "Launch", "webMAN Commands - Launching Game...", "webMAN Commands - Successfully Launched Game." },
            };
            foreach (string[] row in expected)
            {
                SelfCheckAssert.Equal(row[1], StatusTexts.WebManBusy(row[0]), row[0] + " busy");
                SelfCheckAssert.Equal(row[2], StatusTexts.WebManDone(row[0]), row[0] + " done");
            }
        }

        private static void WebManUnmountNoPeriod()
        {
            SelfCheckAssert.Equal("webMAN Commands - Unmounting Game...", StatusTexts.WebManBusy("Unmount"), "Unmount busy");
            SelfCheckAssert.Equal("webMAN Commands - Successfully Unmounted Game", StatusTexts.WebManDone("Unmount"), "Unmount done");
        }

        private static void WebManUnknownKind()
        {
            SelfCheckAssert.True(StatusTexts.WebManBusy("Nope") == null, "unknown busy is null");
            SelfCheckAssert.True(StatusTexts.WebManDone(null) == null, "null done is null");
        }

        private static void NotifyTexts()
        {
            SelfCheckAssert.Equal("No message was entered. Cancelled.", StatusTexts.NoMessageCancelled, "NoMessageCancelled");
            SelfCheckAssert.Equal("webMAN Commands - Notifying Message...", StatusTexts.NotifyBusy(), "NotifyBusy");
            SelfCheckAssert.Equal("webMAN Commands - Message Notified: hi", StatusTexts.NotifyDone("hi"), "NotifyDone");
        }
    }
}
#endif

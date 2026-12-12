#if SELFCHECK
using System;
using System.Collections.Generic;
using System.Globalization;
using ArisenStudio.Services;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Pure-text checks for the PS3 Backup Files Manager (Ps3ToolText) and the boot_plugins.txt line rules (BootPluginsFile).
    /// Canned input only: no file, console, socket or dialog. Not compiled or run when written.
    /// Registration: add <c>Ps3BackupBootPluginsChecks.AddTo(cases);</c> after <c>IntegrationChecks.AddTo(cases);</c> in
    /// SelfCheckRunner.Run, and add <c>Tests\SelfCheck\Ps3BackupBootPluginsChecks.cs</c> to the csproj.
    /// </summary>
    internal static class Ps3BackupBootPluginsChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("Ps3Backup.SizeText.MissingFile", SizeTextMissingFile));
            cases.Add(new SelfCheckCase("Ps3Backup.SizeText.Unformatted", SizeTextUnformatted));
            cases.Add(new SelfCheckCase("Ps3Backup.SizeText.Formatted", SizeTextFormatted));
            cases.Add(new SelfCheckCase("Ps3Backup.CreatedOn.LocalTime", CreatedOnLocalTime));
            cases.Add(new SelfCheckCase("Ps3Backup.Messages.MissingLocalFileWarning", MissingLocalFileWarningText));
            cases.Add(new SelfCheckCase("Ps3Backup.Messages.BackupRestore", BackupRestoreTexts));
            cases.Add(new SelfCheckCase("Ps3Boot.ParseLines.LineEndings", BootParseLineEndings));
            cases.Add(new SelfCheckCase("Ps3Boot.ParseLines.CommentsAndBlanks", BootParseCommentsAndBlanks));
            cases.Add(new SelfCheckCase("Ps3Boot.Serialize.EmptyAndCrlf", BootSerializeEmptyAndCrlf));
        }

        private static void SizeTextMissingFile()
        {
            SelfCheckAssert.Equal("No File Exists", Ps3ToolText.BackupSizeText(false, 4096, false, "Bytes"), "missing file, unformatted");
            SelfCheckAssert.Equal("No File Exists", Ps3ToolText.BackupSizeText(false, 4096, true, "Bytes"), "missing file, formatted");
        }

        private static void SizeTextUnformatted()
        {
            SelfCheckAssert.Equal("0 Bytes", Ps3ToolText.BackupSizeText(true, 0, false, "Bytes"), "zero bytes");
            SelfCheckAssert.Equal("1234 Bytes", Ps3ToolText.BackupSizeText(true, 1234, false, "Bytes"), "1234 bytes, no scaling");
            SelfCheckAssert.Equal("1024 Bytes", Ps3ToolText.BackupSizeText(true, 1024, false, "Bytes"), "unformatted never scales");
        }

        private static void SizeTextFormatted()
        {
            SelfCheckAssert.Equal("0 B", Ps3ToolText.BackupSizeText(true, 0, true, "Bytes"), "zero, formatted");
            SelfCheckAssert.Equal("512 B", Ps3ToolText.BackupSizeText(true, 512, true, "Bytes"), "512 B");
            SelfCheckAssert.Equal("1 KB", Ps3ToolText.BackupSizeText(true, 1024, true, "Bytes"), "exactly 1 KB");
            SelfCheckAssert.Equal("3 MB", Ps3ToolText.BackupSizeText(true, 3L * 1024 * 1024, true, "Bytes"), "3 MB");
            SelfCheckAssert.Equal("5 EB", Ps3ToolText.BackupSizeText(true, 5L << 60, true, "Bytes"), "5 EB, top unit");
            string expected = (1.5).ToString("#.##", CultureInfo.CurrentCulture) + " KB";
            SelfCheckAssert.Equal(expected, Ps3ToolText.BackupSizeText(true, 1536, true, "Bytes"), "1.5 KB, culture decimal");
        }

        private static void CreatedOnLocalTime()
        {
            DateTime utc = new DateTime(2026, 11, 23, 10, 0, 0, DateTimeKind.Utc);
            SelfCheckAssert.Equal(utc.ToLocalTime().ToString(), Ps3ToolText.CreatedOnText(utc), "created on is local time, default ToString");
        }

        private static void MissingLocalFileWarningText()
        {
            string expected = "Local file: game.sprx for game: Game Title can't be found at path: /tmp/game.sprx.\n\n"
                + "If you have moved this file then edit the backup and choose the locate the file, otherwise re-install your game update and backup the orginal game file again.";
            SelfCheckAssert.Equal(expected, Ps3ToolText.MissingLocalFileWarning("game.sprx", "Game Title", "/tmp/game.sprx"), "missing warning text, verbatim");
        }

        private static void BackupRestoreTexts()
        {
            SelfCheckAssert.Equal("Successfully backed up file a.sprx from /dev_hdd0/game/a.sprx.", Ps3ToolText.BackupSuccessText("a.sprx", "/dev_hdd0/game/a.sprx"), "backup success");
            SelfCheckAssert.Equal("There was a problem downloading the file. Make sure the file exists on your console.", Ps3ToolText.BackupFailedText(), "backup failure, no exception text");
            SelfCheckAssert.Equal("Successfully restored file: a.sprx to path: /dev_hdd0/game/a.sprx", Ps3ToolText.RestoreSuccessText("a.sprx", "/dev_hdd0/game/a.sprx"), "restore success");
            SelfCheckAssert.Equal("There was an issue restoring this file. Make sure the file exists on your computer and try again.", Ps3ToolText.RestoreFailedText(), "restore failure, no exception text");
        }

        private static void BootParseLineEndings()
        {
            SelfCheckAssert.Equal(2, BootPluginsFile.ParseLines("a\rb").Count, "lone CR ends a line");
            SelfCheckAssert.Equal(1, BootPluginsFile.ParseLines("a\n").Count, "final newline adds no empty row");
            SelfCheckAssert.Equal(1, BootPluginsFile.ParseLines("\n").Count, "a file of one newline has one empty row");
            SelfCheckAssert.Equal("", BootPluginsFile.ParseLines("\n")[0], "that row is empty");
        }

        private static void BootParseCommentsAndBlanks()
        {
            List<string> lines = BootPluginsFile.ParseLines("# off\n/dev_hdd0/plugins/a.sprx\n\n");
            SelfCheckAssert.Equal(3, lines.Count, "comment, plugin and blank rows are all kept");
            SelfCheckAssert.Equal("# off", lines[0], "comment line kept verbatim");
            SelfCheckAssert.Equal("", lines[2], "middle or last blank row kept");
        }

        private static void BootSerializeEmptyAndCrlf()
        {
            SelfCheckAssert.Equal("", BootPluginsFile.Serialize(new string[0], "\n"), "empty list writes an empty file");
            SelfCheckAssert.Equal("a\r\n\r\nb\r\n", BootPluginsFile.Serialize(new string[] { "a", null, "b" }, "\r\n"), "CRLF, null entry written as empty line");
        }
    }
}
#endif

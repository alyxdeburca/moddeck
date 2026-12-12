#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Extensions;
using ArisenStudio.Models.Resources;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Offline checks for CustomModRules: required fields and their messages, the '..' name rule (through SafePath), and
    /// the field mapping onto CustomItemData. Canned values only. Not compiled or run when written (no Mono on the builder host).
    /// Registration: add <c>CustomModRulesChecks.AddTo(cases);</c> to SelfCheckRunner.Run.
    /// </summary>
    internal static class CustomModRulesChecks
    {
        /// <summary>
        /// Register the cases.
        /// </summary>
        /// <param name="cases"> The list the runner executes. </param>
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("CustomMods.Validate.CleanValuesAccepted", CleanValuesAccepted));
            cases.Add(new SelfCheckCase("CustomMods.Validate.BlankNameRejected", BlankNameRejected));
            cases.Add(new SelfCheckCase("CustomMods.Validate.DotOnlyNamesRejected", DotOnlyNamesRejected));
            cases.Add(new SelfCheckCase("CustomMods.Validate.PlainNamesAccepted", PlainNamesAccepted));
            cases.Add(new SelfCheckCase("CustomMods.Validate.RequiredMessagesMatchOld", RequiredMessagesMatchOld));
            cases.Add(new SelfCheckCase("CustomMods.Validate.FileRowNeedsBothPaths", FileRowNeedsBothPaths));
            cases.Add(new SelfCheckCase("CustomMods.CopyTo.KeepsNameVersionTypeCategory", CopyToKeepsNameVersionTypeCategory));
            cases.Add(new SelfCheckCase("CustomMods.CopyTo.KeepsEveryFileRow", CopyToKeepsEveryFileRow));
            cases.Add(new SelfCheckCase("CustomMods.CopyTo.BlankDescriptionUsesPlaceholder", CopyToBlankDescriptionUsesPlaceholder));
            cases.Add(new SelfCheckCase("CustomMods.PlatformIndex.MatchesListOrder", PlatformIndexMatchesListOrder));
            cases.Add(new SelfCheckCase("CustomMods.Validate.PlatformMissingRefused", PlatformMissingRefused));
        }

        // D-125: no platform chosen is a validation error, never a silent save as PS3.
        private static void PlatformMissingRefused()
        {
            CustomModFormValues values = Good();
            values.PlatformChosen = false;

            IList<CustomModProblem> problems = CustomModRules.Validate(values);
            SelfCheckAssert.Equal(1, problems.Count, "one problem for a missing platform");
            SelfCheckAssert.Equal("Platform", problems[0].Field, "the problem names the platform field");
        }

        private static CustomModFormValues Good()
        {
            CustomModFormValues values = new CustomModFormValues
            {
                Platform = Platform.PS3,
                CategoryType = CategoryType.Game,
                Category = "Canned Game",
                Name = "Canned Mod",
                ModType = "EBOOT",
                Version = "1.0",
                Description = "A canned description."
            };
            values.Files.Add(new CustomModFileRow
            {
                LocalPath = "canned/EBOOT.BIN",
                InstallPath = "/dev_hdd0/game/CANNED0001/USRDIR/EBOOT.BIN"
            });
            return values;
        }

        private static CustomModProblem Find(IList<CustomModProblem> problems, string field)
        {
            foreach (CustomModProblem problem in problems)
            {
                if (problem.Field == field)
                {
                    return problem;
                }
            }

            return null;
        }

        private static void CleanValuesAccepted()
        {
            SelfCheckAssert.Equal(0, CustomModRules.Validate(Good()).Count, "a complete form has no problems");
        }

        private static void BlankNameRejected()
        {
            CustomModFormValues empty = Good();
            empty.Name = string.Empty;
            SelfCheckAssert.NotNull(Find(CustomModRules.Validate(empty), "Name"), "an empty name is refused");

            CustomModFormValues spaces = Good();
            spaces.Name = "   ";
            SelfCheckAssert.NotNull(Find(CustomModRules.Validate(spaces), "Name"), "a white-space name is refused");
        }

        private static void DotOnlyNamesRejected()
        {
            string[] names = { ".", "..", " .. ", "..." };
            foreach (string name in names)
            {
                CustomModFormValues values = Good();
                values.Name = name;
                SelfCheckAssert.NotNull(Find(CustomModRules.Validate(values), "Name"), "the name '" + name + "' is refused");
            }
        }

        private static void PlainNamesAccepted()
        {
            string[] names = { "Canned Mod", "Mod v1.2", "...ok" };
            foreach (string name in names)
            {
                CustomModFormValues values = Good();
                values.Name = name;
                SelfCheckAssert.True(Find(CustomModRules.Validate(values), "Name") == null, "the name '" + name + "' is accepted");
            }
        }

        private static void RequiredMessagesMatchOld()
        {
            CustomModFormValues noCategory = Good();
            noCategory.Category = string.Empty;
            SelfCheckAssert.Equal("You must choose a category/game.", Find(CustomModRules.Validate(noCategory), "Category").Message, "category message");

            CustomModFormValues noModType = Good();
            noModType.ModType = string.Empty;
            SelfCheckAssert.Equal("You must choose a mod type.", Find(CustomModRules.Validate(noModType), "ModType").Message, "mod type message");

            CustomModFormValues noVersion = Good();
            noVersion.Version = " ";
            SelfCheckAssert.Equal("You must enter a version. Enter '1.0' if it doesn't have one.", Find(CustomModRules.Validate(noVersion), "Version").Message, "version message");

            CustomModFormValues noFiles = Good();
            noFiles.Files.Clear();
            SelfCheckAssert.Equal("You must have at least one file.", Find(CustomModRules.Validate(noFiles), "Files").Message, "files message");

            CustomModFormValues everything = Good();
            everything.Category = string.Empty;
            everything.ModType = string.Empty;
            everything.Version = string.Empty;
            everything.Files.Clear();
            SelfCheckAssert.Equal(4, CustomModRules.Validate(everything).Count, "all four missing fields are reported");
        }

        private static void FileRowNeedsBothPaths()
        {
            CustomModFormValues noInstall = Good();
            noInstall.Files[0].InstallPath = string.Empty;
            SelfCheckAssert.NotNull(Find(CustomModRules.Validate(noInstall), "Files"), "a file row without an install path is refused");

            CustomModFormValues noLocal = Good();
            noLocal.Files[0].LocalPath = " ";
            SelfCheckAssert.NotNull(Find(CustomModRules.Validate(noLocal), "Files"), "a file row without a local path is refused");
        }

        private static void CopyToKeepsNameVersionTypeCategory()
        {
            CustomModFormValues values = Good();
            values.Platform = Platform.XBOX360;
            values.CategoryType = CategoryType.Homebrew;
            values.Name = "  Canned Mod  ";

            CustomItemData target = new CustomItemData { Id = 4242 };
            CustomModRules.CopyTo(values, target, "No Input");

            SelfCheckAssert.Equal("Canned Mod", target.Name, "name is trimmed and kept");
            SelfCheckAssert.Equal("1.0", target.Version, "version is kept");
            SelfCheckAssert.Equal("EBOOT", target.ModType, "mod type is kept");
            SelfCheckAssert.Equal("Canned Game", target.Category, "category is kept");
            SelfCheckAssert.Equal(Platform.XBOX360, target.Platform, "platform is kept");
            SelfCheckAssert.Equal(CategoryType.Homebrew, target.CategoryType, "category type is kept");
            SelfCheckAssert.Equal("A canned description.", target.Description, "description text is kept");
            SelfCheckAssert.Equal(4242, target.Id, "id is not changed by the copy");
        }

        private static void CopyToKeepsEveryFileRow()
        {
            CustomModFormValues values = Good();
            values.Files.Add(new CustomModFileRow
            {
                LocalPath = "canned/CFG.TXT",
                InstallPath = "/dev_hdd0/game/CANNED0001/USRDIR/CFG.TXT"
            });

            CustomItemData target = new CustomItemData();
            CustomModRules.CopyTo(values, target, "No Input");

            SelfCheckAssert.Equal(2, target.Files.Count, "both rows are kept");
            SelfCheckAssert.Equal("canned/EBOOT.BIN", target.Files[0].Name, "first row local path");
            SelfCheckAssert.Equal("/dev_hdd0/game/CANNED0001/USRDIR/CFG.TXT", target.Files[1].Value, "second row install path");
        }

        private static void CopyToBlankDescriptionUsesPlaceholder()
        {
            CustomModFormValues values = Good();
            values.Description = "   ";

            CustomItemData target = new CustomItemData();
            CustomModRules.CopyTo(values, target, "No Input");

            SelfCheckAssert.Equal("No Input", target.Description, "a blank description stores the placeholder");
        }

        private static void PlatformIndexMatchesListOrder()
        {
            SelfCheckAssert.Equal<Platform?>(Platform.PS3, CustomModRules.PlatformForIndex(0), "index 0 is PlayStation 3");
            SelfCheckAssert.Equal<Platform?>(Platform.PS4, CustomModRules.PlatformForIndex(1), "index 1 is PlayStation 4");
            SelfCheckAssert.Equal<Platform?>(Platform.XBOX360, CustomModRules.PlatformForIndex(2), "index 2 is Xbox 360");
            SelfCheckAssert.Equal<Platform?>(null, CustomModRules.PlatformForIndex(3), "index 3 has no platform");
        }
    }
}
#endif

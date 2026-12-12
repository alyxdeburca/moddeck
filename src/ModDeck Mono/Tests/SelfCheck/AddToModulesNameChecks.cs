#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Pure checks for AddToModulesName (Xbox Add to Modules naming; old MainWindow.cs:4272-4281). No dialogs, no files.
    /// Registration: add <c>AddToModulesNameChecks.AddTo(cases);</c> to SelfCheckRunner.Run after IntegrationChecks.AddTo,
    /// and add <c>Tests\SelfCheck\AddToModulesNameChecks.cs</c> to the csproj after IntegrationChecks.cs.
    /// </summary>
    internal static class AddToModulesNameChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("AddToModules.Name.NoKeepsFileName", NoKeepsFileName));
            cases.Add(new SelfCheckCase("AddToModules.Name.NoIgnoresTypedName", NoIgnoresTypedName));
            cases.Add(new SelfCheckCase("AddToModules.Name.YesUsesTrimmedName", YesUsesTrimmedName));
            cases.Add(new SelfCheckCase("AddToModules.Name.YesBlankRefused", YesBlankRefused));
            cases.Add(new SelfCheckCase("AddToModules.Name.DefaultRenameWithoutExtension", DefaultRenameWithoutExtension));
            cases.Add(new SelfCheckCase("AddToModules.Name.YesKeepsTypedExtension", YesKeepsTypedExtension));
            cases.Add(new SelfCheckCase("AddToModules.Name.YesCancelRefused", YesCancelRefused));
        }

        private static void NoKeepsFileName()
        {
            string name;
            SelfCheckAssert.True(AddToModulesName.TryResolve(false, "default.xex", null, out name), "No should resolve");
            SelfCheckAssert.Equal("default.xex", name, "No keeps the console file name");
        }

        private static void NoIgnoresTypedName()
        {
            string name;
            SelfCheckAssert.True(AddToModulesName.TryResolve(false, "default.xex", "Other", out name), "No should resolve");
            SelfCheckAssert.Equal("default.xex", name, "No must not use the typed text");
        }

        private static void YesUsesTrimmedName()
        {
            string name;
            SelfCheckAssert.True(AddToModulesName.TryResolve(true, "default.xex", "  My Mod ", out name), "Yes with text should resolve");
            SelfCheckAssert.Equal("My Mod.xex", name, "Yes uses the typed name, trimmed, with the extension put back");
        }

        private static void DefaultRenameWithoutExtension()
        {
            SelfCheckAssert.Equal("default", AddToModulesName.DefaultRenameText("default.xex"), "prompt starts without .xex");
            SelfCheckAssert.Equal(string.Empty, AddToModulesName.DefaultRenameText(null), "null name gives empty prompt");
        }

        private static void YesKeepsTypedExtension()
        {
            string name;
            SelfCheckAssert.True(AddToModulesName.TryResolve(true, "default.xex", "Other.XEX", out name), "typed name with extension should resolve");
            SelfCheckAssert.Equal("Other.XEX", name, "a typed extension is not added twice");
        }

        private static void YesBlankRefused()
        {
            string name;
            SelfCheckAssert.True(!AddToModulesName.TryResolve(true, "default.xex", string.Empty, out name), "Yes with empty text must be refused");
            SelfCheckAssert.True(!AddToModulesName.TryResolve(true, "default.xex", "   ", out name), "Yes with spaces must be refused");
        }

        private static void YesCancelRefused()
        {
            string name;
            SelfCheckAssert.True(!AddToModulesName.TryResolve(true, "default.xex", null, out name), "Yes with a cancelled prompt must be refused");
        }
    }
}
#endif

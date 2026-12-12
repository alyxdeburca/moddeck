#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Controls;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for the Linux UI font choice (Controls/Theme/AppFonts.cs): the fallback chain with a fake font-exists test,
    /// the Windows face mapping, and the 9.25 pt size the skin keeps. No font is loaded. Registration: add
    /// <c>AppFontChecks.AddTo(cases);</c> to SelfCheckRunner.Run, and add <c>Tests\SelfCheck\AppFontChecks.cs</c> to the csproj.
    /// </summary>
    internal static class AppFontChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("AppFont.Chain.SegoeWinsWhenInstalled", SegoeWinsWhenInstalled));
            cases.Add(new SelfCheckCase("AppFont.Chain.FirstInstalledWins", FirstInstalledWins));
            cases.Add(new SelfCheckCase("AppFont.Chain.CaseIgnoredAndChainSpellingKept", CaseIgnoredAndChainSpellingKept));
            cases.Add(new SelfCheckCase("AppFont.Chain.GenericWhenNothingInstalled", GenericWhenNothingInstalled));
            cases.Add(new SelfCheckCase("AppFont.Chain.NoTestIsGeneric", NoTestIsGeneric));
            cases.Add(new SelfCheckCase("AppFont.Face.WindowsFacesAreRecognised", WindowsFacesAreRecognised));
            cases.Add(new SelfCheckCase("AppFont.Face.ResolveMapsOnlyWindowsFaces", ResolveMapsOnlyWindowsFaces));
            cases.Add(new SelfCheckCase("AppFont.Size.WindowsPointSizeIsTheSkinMinimum", WindowsPointSizeIsTheSkinMinimum));
        }

        // A fake "installed" list: the names compared without case, as the real test does.
        private static Func<string, bool> Installed(params string[] names)
        {
            return name =>
            {
                foreach (string installed in names)
                {
                    if (string.Equals(installed, name, StringComparison.OrdinalIgnoreCase)) return true;
                }
                return false;
            };
        }

        private static void SegoeWinsWhenInstalled()
        {
            string family = AppFonts.ChooseFamily(AppFonts.Chain, Installed("Segoe UI", "Noto Sans", "DejaVu Sans"));
            SelfCheckAssert.Equal("Segoe UI", family, "Segoe UI is first in the chain, so it wins when installed");
        }

        private static void FirstInstalledWins()
        {
            string family = AppFonts.ChooseFamily(AppFonts.Chain, Installed("DejaVu Sans", "Noto Sans"));
            SelfCheckAssert.Equal("Noto Sans", family, "Noto Sans comes before DejaVu Sans in the chain");
        }

        private static void CaseIgnoredAndChainSpellingKept()
        {
            string family = AppFonts.ChooseFamily(AppFonts.Chain, Installed("dejavu sans"));
            SelfCheckAssert.Equal("DejaVu Sans", family, "the chain's own spelling is returned");
        }

        private static void GenericWhenNothingInstalled()
        {
            string family = AppFonts.ChooseFamily(AppFonts.Chain, Installed("Comic Neue"));
            SelfCheckAssert.Equal(AppFonts.GenericFace, family, "no chain name installed gives the generic face");
        }

        private static void NoTestIsGeneric()
        {
            SelfCheckAssert.Equal(AppFonts.GenericFace, AppFonts.ChooseFamily(AppFonts.Chain, null), "a missing test gives the generic face");
            SelfCheckAssert.Equal(AppFonts.GenericFace, AppFonts.ChooseFamily(null, Installed("DejaVu Sans")), "a missing chain gives the generic face");
        }

        private static void WindowsFacesAreRecognised()
        {
            SelfCheckAssert.True(AppFonts.IsWindowsFace("Segoe UI"), "Segoe UI is a Windows face");
            SelfCheckAssert.True(AppFonts.IsWindowsFace("Segoe UI Semibold"), "a Segoe UI weight is a Windows face");
            SelfCheckAssert.True(!AppFonts.IsWindowsFace("Noto Sans"), "Noto Sans is not a Windows face");
            SelfCheckAssert.True(!AppFonts.IsWindowsFace(null), "no name is not a Windows face");
        }

        private static void ResolveMapsOnlyWindowsFaces()
        {
            SelfCheckAssert.Equal("DejaVu Sans", AppFonts.ResolveFamily("Segoe UI", "DejaVu Sans"), "a Windows face takes the chosen family");
            SelfCheckAssert.Equal("DejaVu Sans", AppFonts.ResolveFamily("Segoe UI Semibold", "DejaVu Sans"), "a Segoe UI weight takes it too");
            SelfCheckAssert.Equal("Consolas", AppFonts.ResolveFamily("Consolas", "DejaVu Sans"), "other families are kept");
            SelfCheckAssert.Equal("DejaVu Sans", AppFonts.ResolveFamily(null, "DejaVu Sans"), "no name takes the chosen family");
        }

        private static void WindowsPointSizeIsTheSkinMinimum()
        {
            SelfCheckAssert.Equal(9.25F, AppFonts.WindowsPointSize, "the Windows control text is 9.25 pt");
            SelfCheckAssert.Equal(OldDarkSkin.MinimumFontSize, AppFonts.WindowsPointSize, "the skin keeps the same point size");
        }
    }
}
#endif

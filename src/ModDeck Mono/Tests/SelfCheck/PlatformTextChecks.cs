#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Offline checks for <see cref="PlatformText.Parse"/>: exact text, case variants, the Xbox360 spelling, empty, null,
    /// garbage, the eight profile-combo texts, and each of the three enum values round-tripping. Pure; not compiled or run
    /// when written. Registration: <c>PlatformTextChecks.AddTo(cases);</c> in SelfCheckRunner.Run after IntegrationChecks.AddTo,
    /// and <c>Tests\SelfCheck\PlatformTextChecks.cs</c> in the csproj.
    /// </summary>
    internal static class PlatformTextChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("PlatformText.Parse.Exact", ParseExact));
            cases.Add(new SelfCheckCase("PlatformText.Parse.CaseVariants", ParseCaseVariants));
            cases.Add(new SelfCheckCase("PlatformText.Parse.Xbox360Spelling", ParseXbox360Spelling));
            cases.Add(new SelfCheckCase("PlatformText.Parse.ComboTexts", ParseComboTexts));
            cases.Add(new SelfCheckCase("PlatformText.Parse.Empty", ParseEmpty));
            cases.Add(new SelfCheckCase("PlatformText.Parse.Null", ParseNull));
            cases.Add(new SelfCheckCase("PlatformText.Parse.Garbage", ParseGarbage));
            cases.Add(new SelfCheckCase("PlatformText.Parse.RoundTrip", ParseRoundTrip));
            cases.Add(new SelfCheckCase("PlatformText.Enum.ThreeValues", EnumHasThreeValues));
        }

        private static void Expect(string text, Platform? expected)
        {
            SelfCheckAssert.Equal<Platform?>(expected, PlatformText.Parse(text), "Parse(\"" + text + "\")");
        }

        private static void ParseExact()
        {
            Expect("PlayStation 3", Platform.PS3);
            Expect("PlayStation 4", Platform.PS4);
            Expect("Xbox 360", Platform.XBOX360);
            Expect("PS3", Platform.PS3);
            Expect("PS4", Platform.PS4);
            Expect("XBOX360", Platform.XBOX360);
            Expect("XBOX", Platform.XBOX360);
        }

        private static void ParseCaseVariants()
        {
            Expect("playstation 3", Platform.PS3);
            Expect("PLAYSTATION 4", Platform.PS4);
            Expect("xbox 360", Platform.XBOX360);
            Expect("ps3", Platform.PS3);
            Expect("ps4", Platform.PS4);
            Expect("xbox", Platform.XBOX360);
            Expect("  PS4  ", Platform.PS4);
            Expect("\tXbox 360\n", Platform.XBOX360);
        }

        private static void ParseXbox360Spelling()
        {
            // The enum name in any case, with no space: must reach XBOX360, not fall through to null.
            Expect("Xbox360", Platform.XBOX360);
            Expect("xbox360", Platform.XBOX360);
            Expect("XBOX360", Platform.XBOX360);
        }

        private static void ParseComboTexts()
        {
            // The eight texts of the NewProfileDialog platform combo (port NewProfileDialog.cs:79-86).
            Expect("PlayStation 3 (Fat)", Platform.PS3);
            Expect("PlayStation 3 (Slim)", Platform.PS3);
            Expect("PlayStation 3 (Super Slim)", Platform.PS3);
            Expect("PlayStation 4 (All Models)", Platform.PS4);
            Expect("Xbox 360 (Fat/White)", Platform.XBOX360);
            Expect("Xbox 360 Elite (Fat/Black)", Platform.XBOX360);
            Expect("Xbox 360 S (Slim)", Platform.XBOX360);
            Expect("Xbox 360 E (Slim E)", Platform.XBOX360);
        }

        private static void ParseEmpty()
        {
            Expect(string.Empty, null);
            Expect("   ", null);
        }

        private static void ParseNull()
        {
            Expect(null, null);
        }

        private static void ParseGarbage()
        {
            Expect("PS5", null);
            Expect("PS", null);
            Expect("PS 3", null);
            Expect("PlayStation", null);
            Expect("Xbox", Platform.XBOX360);
            Expect("Xbox 360 X", null);
            Expect("Wii", null);
            Expect("3", null);
            Expect("PS3;PS4", null);
        }

        private static void ParseRoundTrip()
        {
            // Each enum value parses back from its name and from its description.
            Platform[] values = { Platform.PS3, Platform.PS4, Platform.XBOX360 };
            string[] descriptions = { "PlayStation 3", "PlayStation 4", "Xbox 360" };

            for (int i = 0; i < values.Length; i++)
            {
                Expect(values[i].ToString(), values[i]);
                Expect(descriptions[i], values[i]);
            }
        }

        private static void EnumHasThreeValues()
        {
            // If a value is added, the mapping above and the description table must be updated with it.
            SelfCheckAssert.Equal(3, Enum.GetValues(typeof(Platform)).Length, "Platform value count");
        }
    }
}
#endif

#if SELFCHECK
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using ArisenStudio.Controls;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Console picture checks, offline. Every console type maps to a picture name that is in the assembly manifest,
    /// the mapping matches the old setup wizard, and a missing picture gives null instead of an exception.
    /// Registration: <c>ConsoleIconChecks.AddTo(cases);</c> in SelfCheckRunner.Run, and
    /// <c>Tests\SelfCheck\ConsoleIconChecks.cs</c> in the csproj.
    /// </summary>
    internal static class ConsoleIconChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("ConsoleIcons.Mapping.EveryPlatformTypeHasAPrefixedName", MappingNamesPrefixed));
            cases.Add(new SelfCheckCase("ConsoleIcons.Mapping.MatchesOldSetupWizard", MappingMatchesOldWizard));
            cases.Add(new SelfCheckCase("ConsoleIcons.Manifest.EveryMappedNameIsEmbedded", MappedNamesEmbedded));
            cases.Add(new SelfCheckCase("ConsoleIcons.Load.EveryPictureDecodes", EveryPictureDecodes));
            cases.Add(new SelfCheckCase("ConsoleIcons.Load.MissingNameGivesNull", MissingNameGivesNull));
        }

        private static void MappingNamesPrefixed()
        {
            foreach (PlatformType type in Enum.GetValues(typeof(PlatformType)))
            {
                string name = ConsoleIcons.ResourceNameFor(type);
                SelfCheckAssert.True(!string.IsNullOrEmpty(name), type + " has no picture name");
                SelfCheckAssert.True(name.StartsWith(ConsoleIcons.ResourcePrefix, StringComparison.Ordinal),
                    type + " -> " + name + " lacks the ArisenStudio.Icons. prefix");
            }
        }

        private static void MappingMatchesOldWizard()
        {
            Expect(PlatformType.PlayStation3Fat, "PlayStation3Fat.png");
            Expect(PlatformType.PlayStation3Slim, "PlayStation3Slim.png");
            Expect(PlatformType.PlayStation3SuperSlim, "PlayStation3Slim.png");
            Expect(PlatformType.PlayStation4, "playstation4.png");
            Expect(PlatformType.Xbox360FatWhite, "XboxFat.png");
            Expect(PlatformType.Xbox360EliteFatBlack, "XboxFatElite.png");
            Expect(PlatformType.Xbox360Slim, "XboxSlim.png");
            Expect(PlatformType.Xbox360SlimE, "XboxSlimE.png");

            // An out-of-range value falls back to the PlayStation 3 Fat picture, as the old form did.
            Expect((PlatformType)999, "PlayStation3Fat.png");
        }

        private static void MappedNamesEmbedded()
        {
            HashSet<string> manifest = new HashSet<string>(
                Assembly.GetExecutingAssembly().GetManifestResourceNames(), StringComparer.Ordinal);

            foreach (PlatformType type in Enum.GetValues(typeof(PlatformType)))
            {
                string name = ConsoleIcons.ResourceNameFor(type);
                SelfCheckAssert.True(manifest.Contains(name), type + " -> " + name + " is not in the assembly manifest");
            }
        }

        private static void EveryPictureDecodes()
        {
            foreach (PlatformType type in Enum.GetValues(typeof(PlatformType)))
            {
                Image image = ConsoleIcons.For(type);
                SelfCheckAssert.NotNull(image, type + " picture did not load from the embedded resources");
            }
        }

        private static void MissingNameGivesNull()
        {
            Image missing = ConsoleIcons.Load(ConsoleIcons.ResourcePrefix + "no-such-console.png");
            SelfCheckAssert.True(missing == null, "a missing picture name should load as null");

            Image nothing = ConsoleIcons.Load(null);
            SelfCheckAssert.True(nothing == null, "a null picture name should load as null");
        }

        private static void Expect(PlatformType type, string file)
        {
            SelfCheckAssert.Equal(ConsoleIcons.ResourcePrefix + file, ConsoleIcons.ResourceNameFor(type), type.ToString());
        }
    }
}
#endif

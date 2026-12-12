#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Services.Adapters;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>Pure checks of the shell lookup's platform rule (ShellLookupAdapter.TryPlatform). The catalog lookups need data, so they are not here.</summary>
    internal static class ShellLookupChecks
    {
        /// <summary>Registers the pure lookup checks.</summary>
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("ShellLookup.KnownPlatformNamesMatch", KnownPlatformNamesMatch));
            cases.Add(new SelfCheckCase("ShellLookup.UnknownPlatformIsRefused", UnknownPlatformIsRefused));
            cases.Add(new SelfCheckCase("ShellLookup.PlatformMatchIgnoresCase", PlatformMatchIgnoresCase));
            cases.Add(new SelfCheckCase("ShellLookup.Ps4RowsAreAppsNotMods", Ps4RowsAreAppsNotMods));
        }

        // FindDownloadedMod and FindFavoriteApp / FindDownloadedApp split on PS4: a PS4 row must reach the app path, not the mod path.
        private static void Ps4RowsAreAppsNotMods()
        {
            ArisenStudio.Platform platform;
            SelfCheckAssert.True(ShellLookupAdapter.TryPlatform(AdapterMap.PlatformName(ArisenStudio.Platform.PS4), out platform), "PS4 row text is recognised");
            SelfCheckAssert.True(platform == ArisenStudio.Platform.PS4, "a PS4 row takes the app branch (PS4 has no mod library)");
            SelfCheckAssert.True(ShellLookupAdapter.TryPlatform(AdapterMap.PlatformName(ArisenStudio.Platform.PS3), out platform) && platform != ArisenStudio.Platform.PS4, "a PS3 row keeps the mod branch");
        }

        // The row text is AdapterMap.PlatformName, so each known name maps back to its platform.
        private static void KnownPlatformNamesMatch()
        {
            ArisenStudio.Platform platform;
            SelfCheckAssert.True(ShellLookupAdapter.TryPlatform(AdapterMap.PlatformName(ArisenStudio.Platform.PS3), out platform), "PS3 name is accepted");
            SelfCheckAssert.Equal(ArisenStudio.Platform.PS3, platform, "PS3 name gives PS3");
            SelfCheckAssert.True(ShellLookupAdapter.TryPlatform(AdapterMap.PlatformName(ArisenStudio.Platform.PS4), out platform), "PS4 name is accepted");
            SelfCheckAssert.Equal(ArisenStudio.Platform.PS4, platform, "PS4 name gives PS4");
            SelfCheckAssert.True(ShellLookupAdapter.TryPlatform(AdapterMap.PlatformName(ArisenStudio.Platform.XBOX360), out platform), "Xbox 360 name is accepted");
            SelfCheckAssert.Equal(ArisenStudio.Platform.XBOX360, platform, "Xbox 360 name gives Xbox 360");
        }

        // Anything that is not one of the three names is refused, not defaulted (a refused row gives null, not a wrong mod).
        private static void UnknownPlatformIsRefused()
        {
            ArisenStudio.Platform platform;
            SelfCheckAssert.True(!ShellLookupAdapter.TryPlatform(null, out platform), "null is refused");
            SelfCheckAssert.True(!ShellLookupAdapter.TryPlatform(string.Empty, out platform), "empty is refused");
            SelfCheckAssert.True(!ShellLookupAdapter.TryPlatform("PlayStation 5", out platform), "an unknown platform is refused");
        }

        private static void PlatformMatchIgnoresCase()
        {
            ArisenStudio.Platform platform;
            SelfCheckAssert.True(ShellLookupAdapter.TryPlatform("playstation 4", out platform), "lower-case name is accepted");
            SelfCheckAssert.Equal(ArisenStudio.Platform.PS4, platform, "lower-case PS4 gives PS4");
        }
    }
}
#endif

using System;

namespace ArisenStudio.Shell.Wiring
{
    /// <summary>
    /// The visibility rule for the Custom Mods navigation leaf. The old app hid NavigationItemCustomMods only in Release
    /// builds: the assignment sits inside the #if !DEBUG block of EnableConsoleActions (old MainWindow.cs:10267 to 10268).
    /// A Debug build left the leaf at its designer default, which is visible. The rule does not depend on the platform:
    /// the old assignment is unconditional inside that block.
    /// This type is pure: no WinForms, no settings, no file or network access, so the self-checks can call it offline.
    /// </summary>
    internal static class CustomModsNavRule
    {
        /// <summary>
        /// Owner option. False (the default) keeps the old Release behaviour: the leaf is hidden in a Release build.
        /// True shows the leaf in Release too. Do not set it to true before custom-mod-save lands: the Add button on the
        /// page does not store the mod yet (see the custom-mod-save entry in features-b11/INDEX.md).
        /// </summary>
        public const bool OwnerShowInRelease = false;

        /// <summary>
        /// Returns true when the Custom Mods leaf should be visible.
        /// </summary>
        /// <param name="debugBuild">True when the build defines DEBUG (the old #if !DEBUG block is compiled out).</param>
        /// <param name="ownerShowInRelease">The owner option; true shows the leaf in a Release build.</param>
        public static bool IsVisible(bool debugBuild, bool ownerShowInRelease)
        {
            return debugBuild || ownerShowInRelease;
        }
    }
}

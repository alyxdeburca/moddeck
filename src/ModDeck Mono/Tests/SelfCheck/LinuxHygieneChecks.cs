#if SELFCHECK
using System.Collections.Generic;
using ArisenStudio.Io;
using ArisenStudio.Services;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Linux hygiene checks: the pure choice of the per-user data root (UserDataRoot.Resolve) and the boot plugins
    /// newline default (BootPluginsFile.Serialize). Offline; nothing is read from the environment and no file is written.
    /// Registration: add <c>LinuxHygieneChecks.AddTo(cases);</c> to SelfCheckRunner.Run after
    /// FakeServerPs3ControlChecks.AddTo, and add <c>Io\UserDataRoot.cs</c> and <c>Tests\SelfCheck\LinuxHygieneChecks.cs</c>
    /// to the csproj. The last case depends on the BootPluginsFile.cs change; drop it if the owner keeps the platform newline.
    /// </summary>
    internal static class LinuxHygieneChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("LinuxHygiene.UserDataRoot.PrefersApplicationData", PrefersApplicationData));
            cases.Add(new SelfCheckCase("LinuxHygiene.UserDataRoot.XdgWhenApplicationDataEmpty", XdgWhenApplicationDataEmpty));
            cases.Add(new SelfCheckCase("LinuxHygiene.UserDataRoot.HomeConfigWhenNoXdg", HomeConfigWhenNoXdg));
            cases.Add(new SelfCheckCase("LinuxHygiene.UserDataRoot.RelativeValuesIgnored", RelativeValuesIgnored));
            cases.Add(new SelfCheckCase("LinuxHygiene.UserDataRoot.NothingUsableKeepsEmpty", NothingUsableKeepsEmpty));
            cases.Add(new SelfCheckCase("LinuxHygiene.BootPlugins.DefaultNewLineIsCrLf", BootPluginsDefaultNewLineIsCrLf));
        }

        private static void PrefersApplicationData()
        {
            string root = UserDataRoot.Resolve("/home/u/.config", "/xdg/config", "/home/u");
            SelfCheckAssert.True(root == "/home/u/.config", "ApplicationData should win, got: " + root);
        }

        private static void XdgWhenApplicationDataEmpty()
        {
            string root = UserDataRoot.Resolve(string.Empty, "/xdg/config", "/home/u");
            SelfCheckAssert.True(root == "/xdg/config", "XDG_CONFIG_HOME should be used next, got: " + root);
        }

        private static void HomeConfigWhenNoXdg()
        {
            string root = UserDataRoot.Resolve(null, null, "/home/u");
            SelfCheckAssert.True(root == "/home/u/.config", "HOME/.config should be used last, got: " + root);
        }

        private static void RelativeValuesIgnored()
        {
            // A relative XDG value and a relative home are not used, so the root is not the current directory.
            string root = UserDataRoot.Resolve(string.Empty, "relative/xdg", "relative-home");
            SelfCheckAssert.True(root == string.Empty, "relative values should give the empty value, got: " + root);
        }

        private static void NothingUsableKeepsEmpty()
        {
            string root = UserDataRoot.Resolve(null, null, null);
            SelfCheckAssert.True(root == string.Empty, "no usable value should keep the old empty result, got: " + root);
        }

        private static void BootPluginsDefaultNewLineIsCrLf()
        {
            string text = BootPluginsFile.Serialize(new string[] { "a", "b" });
            SelfCheckAssert.True(text == "a\r\nb\r\n", "default newline should be CRLF as on the old Windows code, got: " + text.Replace("\r", "\\r").Replace("\n", "\\n"));
        }
    }
}
#endif

#if SELFCHECK
using System;
using System.Collections.Generic;
using System.Globalization;
using Humanizer;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Offline checks for the Shims/Humanizer.cs ByteSize output. Each case sets CurrentCulture to InvariantCulture and
    /// restores it in finally, because ByteSize.Humanize formats with CurrentCulture. Pure; not compiled or run when written.
    /// Registration: <c>HumanizerShimChecks.AddTo(cases);</c> after <c>Ps3BackupBootPluginsChecks.AddTo(cases);</c> in
    /// SelfCheckRunner.Run, and <c>Tests\SelfCheck\HumanizerShimChecks.cs</c> in the csproj.
    /// </summary>
    internal static class HumanizerShimChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("HumanizerShim.ByteSize.ZeroDefault", ZeroDefault));
            cases.Add(new SelfCheckCase("HumanizerShim.ByteSize.PlainBytes", PlainBytes));
            cases.Add(new SelfCheckCase("HumanizerShim.ByteSize.ExactUnits", ExactUnits));
            cases.Add(new SelfCheckCase("HumanizerShim.ByteSize.FractionKeepsLeadingDigit", FractionKeepsLeadingDigit));
            cases.Add(new SelfCheckCase("HumanizerShim.ByteSize.TopUnitEb", TopUnitEb));
            cases.Add(new SelfCheckCase("HumanizerShim.ByteSize.ExplicitFormatKept", ExplicitFormatKept));
            cases.Add(new SelfCheckCase("HumanizerShim.ByteSize.ExtensionOnLong", ExtensionOnLong));
            cases.Add(new SelfCheckCase("HumanizerShim.ByteSize.ExplicitHashZeroGap", ExplicitHashZeroGap));
        }

        private static void WithInvariant(Action body)
        {
            CultureInfo saved = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
                body();
            }
            finally
            {
                CultureInfo.CurrentCulture = saved;
            }
        }

        private static void ZeroDefault()
        {
            WithInvariant(() => SelfCheckAssert.Equal("0 B", new ByteSize(0).Humanize(), "zero, default format"));
        }

        private static void PlainBytes()
        {
            WithInvariant(() => SelfCheckAssert.Equal("512 B", 512L.Bytes().Humanize(), "512 bytes"));
        }

        private static void ExactUnits()
        {
            WithInvariant(() =>
            {
                SelfCheckAssert.Equal("1 KB", 1024L.Bytes().Humanize(), "exactly 1 KB");
                SelfCheckAssert.Equal("3 MB", (3L * 1024 * 1024).Bytes().Humanize(), "3 MB");
            });
        }

        private static void FractionKeepsLeadingDigit()
        {
            // 1536 / 1024 = 1.5. "0.##" keeps the leading zero rule; the shim never prints ".5 KB" for this value.
            WithInvariant(() => SelfCheckAssert.Equal("1.5 KB", 1536L.Bytes().Humanize(), "1.5 KB"));
        }

        private static void TopUnitEb()
        {
            WithInvariant(() => SelfCheckAssert.Equal("5 EB", (5L << 60).Bytes().Humanize(), "5 EB, top unit"));
        }

        private static void ExplicitFormatKept()
        {
            WithInvariant(() => SelfCheckAssert.Equal("1.5 KB", 1536L.Bytes().Humanize("#.##"), "explicit #.## still used"));
        }

        private static void ExtensionOnLong()
        {
            // The old call sites pass long values through the extension, so the shim must answer on long.
            WithInvariant(() => SelfCheckAssert.Equal("2 KB", ((long)2048).Bytes().Humanize(), "long extension"));
        }

        private static void ExplicitHashZeroGap()
        {
            // Pins the known gap: an explicit "#" format prints an empty number for zero. Not a parity claim.
            WithInvariant(() => SelfCheckAssert.Equal(" B", 0L.Bytes().Humanize("#"), "zero with explicit # (known gap)"));
        }
    }
}
#endif

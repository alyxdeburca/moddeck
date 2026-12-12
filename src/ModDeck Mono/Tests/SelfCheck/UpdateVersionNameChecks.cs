#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Extensions;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>Self-checks of the version name (old "Beta v3.0.0" text), see Extensions/UpdateExtensions.cs FormatVersionName.</summary>
    internal static class UpdateVersionNameChecks
    {
        /// <summary>Registers the pure self-checks of the version name.</summary>
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("UpdateVersionName.FourPartZeroRevision", FourPartZeroRevision));
            cases.Add(new SelfCheckCase("UpdateVersionName.OldThreeZero", OldThreeZero));
            cases.Add(new SelfCheckCase("UpdateVersionName.NonZeroBuild", NonZeroBuild));
            cases.Add(new SelfCheckCase("UpdateVersionName.RevisionDropped", RevisionDropped));
        }

        // Regression: the old TrimStart('0', '.') turned 0.1.0.0 into "Beta v1.0.0.0".
        private static void FourPartZeroRevision()
        {
            SelfCheckAssert.Equal("Beta v0.1.0", UpdateExtensions.FormatVersionName(new Version(0, 1, 0, 0)), "0.1.0.0 must give Beta v0.1.0, not Beta v1.0.0.0");
        }

        private static void OldThreeZero()
        {
            SelfCheckAssert.Equal("Beta v3.0.0", UpdateExtensions.FormatVersionName(new Version(3, 0, 0, 0)), "3.0.0.0 must give Beta v3.0.0 (old designer text)");
        }

        private static void NonZeroBuild()
        {
            SelfCheckAssert.Equal("Beta v3.0.5", UpdateExtensions.FormatVersionName(new Version(3, 0, 5, 0)), "build 5 must stay in the name");
        }

        private static void RevisionDropped()
        {
            SelfCheckAssert.Equal("Beta v3.0.5", UpdateExtensions.FormatVersionName(new Version(3, 0, 5, 9)), "the revision must not appear in the name");
        }
    }
}
#endif

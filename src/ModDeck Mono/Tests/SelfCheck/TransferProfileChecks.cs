#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Models.Resources;
using ArisenStudio.Services.Adapters;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>Self-checks of the transfer profile rule (settled Q-061), see Services/Adapters/TransferProfileRules.cs.</summary>
    internal static class TransferProfileChecks
    {
        /// <summary>Registers the pure self-checks of the transfer profile rule.</summary>
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("TransferProfile.NotConnectedGivesNothing", NotConnectedGivesNothing));
            cases.Add(new SelfCheckCase("TransferProfile.ConnectedPs3IsUsed", ConnectedPs3IsUsed));
            cases.Add(new SelfCheckCase("TransferProfile.ConnectedNonPs3IsRefused", ConnectedNonPs3IsRefused));
            cases.Add(new SelfCheckCase("TransferProfile.NoProfileGivesNothing", NoProfileGivesNothing));
        }

        // Q-061: a transfer must not fall back to a saved profile while nothing is connected.
        private static void NotConnectedGivesNothing()
        {
            ConsoleProfile ps3 = new ConsoleProfile { Platform = Platform.PS3 };
            SelfCheckAssert.True(TransferProfileRules.ProfileFor(false, ps3) == null, "a PS3 profile must not be used while not connected");
        }

        private static void ConnectedPs3IsUsed()
        {
            ConsoleProfile ps3 = new ConsoleProfile { Platform = Platform.PS3 };
            SelfCheckAssert.True(ReferenceEquals(TransferProfileRules.ProfileFor(true, ps3), ps3), "a connected PS3 profile is used");
        }

        private static void ConnectedNonPs3IsRefused()
        {
            ConsoleProfile xbox = new ConsoleProfile { Platform = Platform.XBOX360 };
            SelfCheckAssert.True(TransferProfileRules.ProfileFor(true, xbox) == null, "a connected Xbox 360 profile is not a PS3 transfer target");
        }

        private static void NoProfileGivesNothing()
        {
            SelfCheckAssert.True(TransferProfileRules.ProfileFor(true, null) == null, "no profile gives no transfer profile");
        }
    }
}
#endif

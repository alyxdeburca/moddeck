using ArisenStudio.Models.Resources;

namespace ArisenStudio.Services.Adapters
{
    /// <summary>
    /// The console profile that PS3 transfers may use (settled Q-061: transfers need a connected console and never fall back
    /// to a saved default profile). Pure logic. Checked by Tests/SelfCheck/TransferProfileChecks.cs (#if SELFCHECK).
    /// </summary>
    internal static class TransferProfileRules
    {
        /// <summary>
        /// Returns the connected PS3 profile, or null when no console is connected or the profile is not a PS3. The
        /// connection's profile is never used while nothing is connected.
        /// </summary>
        public static ConsoleProfile ProfileFor(bool connected, ConsoleProfile connectionProfile)
        {
            if (!connected || connectionProfile == null)
            {
                return null;
            }

            return connectionProfile.Platform == Platform.PS3 ? connectionProfile : null;
        }
    }
}

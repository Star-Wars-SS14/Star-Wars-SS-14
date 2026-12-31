using Content.Shared._SW.Species;
using Robust.Shared.Network;

namespace Content.Server._SW.Species;

public sealed partial class SWSpeciesAccessSystem
{
    /// <summary>Profile-based antagonist spawns do not establish an eligible job.</summary>
    public bool CanUseAntagProfile(NetUserId? user, string species)
    {
        if (SWSpeciesAccess.RequiresExplicitJobs(_prototypes, species))
            return false;

        return !SWSpeciesAccess.RequiresWhitelist(_prototypes, species) ||
            user != null && IsAllowed(user.Value, species);
    }
}

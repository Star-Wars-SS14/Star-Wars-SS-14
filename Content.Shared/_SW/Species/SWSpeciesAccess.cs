using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._SW.Species;

public static class SWSpeciesAccess
{
    public static bool RequiresWhitelist(IPrototypeManager prototypes, string species) =>
        prototypes.TryIndex<SpeciesPrototype>(species, out var prototype) && prototype.ID == species && prototype.SWWhitelist;

    public static bool RequiresExplicitJobs(IPrototypeManager prototypes, string species) =>
        prototypes.TryIndex<SpeciesPrototype>(species, out var prototype) && prototype.ID == species && prototype.SWRequireExplicitJobs;
}

[Serializable, NetSerializable]
public sealed class SWSpeciesAccessEvent(string[] allowed) : EntityEventArgs
{
    public string[] Allowed = allowed;
}

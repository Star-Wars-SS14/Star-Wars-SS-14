using Content.Shared.Clothing;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._SW.DarkSide;

public static class SWDarkSideCorruption
{
    public static readonly ProtoId<LoadoutGroupPrototype> Group = "SWDarkSideCorruption";

    public static ProtoId<LoadoutPrototype>? Resolve(IPrototypeManager prototypes, JobPrototype job, RoleLoadout? loadout)
    {
        var roleId = LoadoutSystem.GetJobPrototype(job.ID);
        if (loadout == null || loadout.Role.Id != roleId ||
            !prototypes.TryIndex(loadout.Role, out var role) || !role.Groups.Contains(Group))
            return null;

        if (!prototypes.TryIndex(Group, out var group) ||
            !loadout.SelectedLoadouts.TryGetValue(Group, out var selected) || selected.Count != 1)
            return null;

        var style = selected[0].Prototype;
        if (!group.Loadouts.Contains(style) || !prototypes.TryIndex(style, out var prototype) || prototype.SWDarkSide == null)
            return null;

        return style;
    }
}

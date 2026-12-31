using Robust.Shared.Player;

namespace Content.Server.Ghost.Roles.Components;

[ByRefEvent]
public record struct TakeGhostRoleEvent(ICommonSession Player)
{
    // SW start: allow faction admission to reject a candidate without withdrawing the role.
    public bool Cancelled { get; set; }
    // SW end
    public bool TookRole { get; set; }
}

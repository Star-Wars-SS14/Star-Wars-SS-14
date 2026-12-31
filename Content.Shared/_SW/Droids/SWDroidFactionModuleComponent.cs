using Content.Shared.Access;
using Robust.Shared.GameStates;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._SW.Droids;

[RegisterComponent, NetworkedComponent]
public sealed partial class SWDroidFactionModuleComponent : Component
{
    [DataField(required: true)]
    public string Faction = string.Empty;

    [DataField]
    public List<ProtoId<AccessLevelPrototype>> LockAccess = new();

    [DataField]
    public ProtoId<JobPrototype>? Job;
}

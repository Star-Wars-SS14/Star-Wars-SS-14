using Content.Shared._SW.ForceAbilities.Mastery;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.ForceUsers.Mastery;

[RegisterComponent, Access(typeof(SWForceMasterySystem))]
public sealed partial class SWForceMasteryComponent : Component
{
    [DataField(required: true)]
    public SWForceMasterySide Side;

    public NetUserId? OwnerUserId;
    public bool AutoOpened;
    public bool Ended;
    public EntProtoId[]? Confirmed;
}

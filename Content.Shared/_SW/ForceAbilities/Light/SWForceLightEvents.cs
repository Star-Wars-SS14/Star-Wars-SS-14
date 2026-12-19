using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._SW.ForceAbilities;

public sealed partial class SWForceStunDroidEvent : EntityTargetActionEvent;
public sealed partial class SWForceProjectEvent : WorldTargetActionEvent;
public sealed partial class SWForceRescueEvent : EntityTargetActionEvent;
public sealed partial class SWForceAcceptRescueEvent : InstantActionEvent;
public sealed partial class SWForceArmorEvent : EntityTargetActionEvent;
public sealed partial class SWForceStasisEvent : EntityTargetActionEvent;
public sealed partial class SWForceMeditationEvent : InstantActionEvent;

[Serializable, NetSerializable]
public sealed partial class SWForceProjectDoAfterEvent : DoAfterEvent
{
    public NetCoordinates Aim;
    public bool Stone;

    public override DoAfterEvent Clone() => new SWForceProjectDoAfterEvent { Aim = Aim, Stone = Stone };
}

[Serializable, NetSerializable]
public sealed partial class SWForceStasisDoAfterEvent : SimpleDoAfterEvent;

[ByRefEvent]
public record struct SWForceGunSpreadEvent(float Multiplier);

[RegisterComponent]
public sealed partial class SWForceInspiredComponent : Component
{
    public readonly HashSet<EntityUid> Sources = new();
}

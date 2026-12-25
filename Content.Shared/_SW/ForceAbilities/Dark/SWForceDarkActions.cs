using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._SW.ForceAbilities;

public sealed partial class SWForceWoundEvent : EntityTargetActionEvent;
public sealed partial class SWForceFearEvent : EntityTargetActionEvent;
public sealed partial class SWForceChargeEvent : EntityTargetActionEvent;
public sealed partial class SWForceScreamEvent : WorldTargetActionEvent;
public sealed partial class SWForceDrainEvent : EntityTargetActionEvent;
public sealed partial class SWForceChainLightningEvent : EntityTargetActionEvent;

[Serializable, NetSerializable]
public sealed partial class SWForceLightningPreparedEvent : SimpleDoAfterEvent;

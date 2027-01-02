using System.Numerics;
using Content.Shared.FixedPoint;
using Robust.Shared.Map;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._SW.ForceAbilities;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class SWForceImmobilizedComponent : Component
{
    [AutoPausedField, DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan Until;

    public bool Stasis;
    public bool Active = true;
}

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class SWForceArmorComponent : Component
{
    [AutoPausedField, DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan Until;

    public FixedPoint2 Remaining = 40;
}

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class SWForceMeditatingComponent : Component
{
    [AutoPausedField, DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan Until;

    [AutoPausedField, DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextPulse;

    public readonly HashSet<EntityUid> Allies = new();
}

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class SWForceRescueOfferComponent : Component
{
    [AutoPausedField, DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan Until;

    public EntityUid Source;
    public EntityUid Action;
}

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class SWForceRescueDriftComponent : Component
{
    [AutoPausedField, DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan Until;

    public MapCoordinates Destination;
    public Vector2 Direction;
}

[RegisterComponent]
public sealed partial class SWForceDebrisComponent : Component
{
    public MapCoordinates Origin;
}

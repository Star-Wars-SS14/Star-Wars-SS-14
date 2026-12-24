using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._SW.StarshipCrash;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class SWStarshipCrashComponent : Component
{
    [DataField, AutoNetworkedField] public bool Active;
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField] public TimeSpan StartedAt;
    [DataField, AutoNetworkedField] public float Heading;
    [DataField, AutoNetworkedField] public int Seed;
    [DataField, AutoNetworkedField] public ProtoId<SWStarshipCrashShipPrototype>? Variant;
    [DataField, AutoNetworkedField] public float ImpactDelay = 15f;
}

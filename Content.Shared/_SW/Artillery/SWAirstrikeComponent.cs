using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._SW.Artillery;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(fieldDeltas: true), AutoGenerateComponentPause]
public sealed partial class SWAirstrikeComponent : Component
{
    public const float Speed = 28f;
    public const float CenterTime = 4f;
    public const float FlareDescent = 3.5f;
    public const float FlareDuration = 120f;
    public const float WingLag = 0.30f;
    public const float WingOffset = 6.5f;

    [DataField, AutoNetworkedField] public bool SignalFlare;
    [DataField, AutoNetworkedField] public bool Active;
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField] public TimeSpan StartedAt;
    [DataField, AutoNetworkedField] public Vector2 Course;
    [DataField, AutoNetworkedField] public Vector2[] Impacts = Array.Empty<Vector2>();
    [DataField, AutoNetworkedField] public float[] ImpactTimes = Array.Empty<float>();
    [DataField, AutoNetworkedField] public ulong Fired;
}

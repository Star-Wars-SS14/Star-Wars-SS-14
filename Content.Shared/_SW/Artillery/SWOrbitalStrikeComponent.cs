using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._SW.Artillery;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class SWOrbitalStrikeComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool Active;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan StartedAt;

    [DataField, AutoNetworkedField]
    public Vector2[] Impacts = Array.Empty<Vector2>();

    [DataField, AutoNetworkedField]
    public float[] ImpactTimes = Array.Empty<float>();

    [DataField, AutoNetworkedField]
    public ushort Fired;

    public bool HasValidSchedule => Impacts.Length is > 0 and <= 9 && Impacts.Length == ImpactTimes.Length;
    public bool HasFired(int index) => (Fired & (1 << index)) != 0;
    public float ImpactAt(int index) => ImpactTimes[index];
}

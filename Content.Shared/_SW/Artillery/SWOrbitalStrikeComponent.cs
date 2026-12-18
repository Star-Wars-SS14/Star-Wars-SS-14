using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Audio;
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
    public ulong Fired;

    [DataField] public bool Precision;
    [DataField] public float SideIntensity = 340f;
    [DataField] public float SideMaxIntensity = 23f;
    [DataField] public float FinalIntensity = 750f;
    [DataField] public float FinalMaxIntensity = 36f;
    [DataField] public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/_SW/Effects/orbital_strike.ogg");

    public bool HasValidSchedule => Impacts.Length is > 0 and <= 37 && Impacts.Length == ImpactTimes.Length;
    public bool HasFired(int index) => (Fired & (1UL << index)) != 0;
    public float ImpactAt(int index) => ImpactTimes[index];
}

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
    public uint Fired;

    [DataField] public bool Precision;
    [DataField] public float SideIntensity = 260f;
    [DataField] public float SideMaxIntensity = 20f;
    [DataField] public float FinalIntensity = 600f;
    [DataField] public float FinalMaxIntensity = 30f;
    [DataField] public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/_SW/Effects/orbital_strike.ogg");

    public bool HasValidSchedule => Impacts.Length is > 0 and <= 17 && Impacts.Length == ImpactTimes.Length;
    public bool HasFired(int index) => (Fired & (1u << index)) != 0;
    public float ImpactAt(int index) => ImpactTimes[index];
}

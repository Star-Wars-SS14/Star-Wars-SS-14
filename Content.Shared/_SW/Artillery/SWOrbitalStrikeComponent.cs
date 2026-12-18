using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Audio;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._SW.Artillery;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true, fieldDeltas: true), AutoGenerateComponentPause]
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
    public ulong[] Fired = new ulong[4];

    [DataField] public int Duration = 10;

    [DataField] public SoundSpecifier ShotSound = new SoundPathSpecifier("/Audio/_SW/Effects/orbital_shot.ogg",
        AudioParams.Default.WithMaxDistance(48f).WithRolloffFactor(0.35f).WithReferenceDistance(8f).WithVariation(0.04f));
    [DataField] public bool Precision;
    [DataField] public float SideIntensity = 340f;
    [DataField] public float SideMaxIntensity = 23f;
    [DataField] public float FinalIntensity = 750f;
    [DataField] public float FinalMaxIntensity = 36f;
    [DataField] public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/_SW/Effects/orbital_strike.ogg");

    public bool HasValidSchedule => Impacts.Length is > 0 and <= 217 && Impacts.Length == ImpactTimes.Length;
    public bool HasFired(int index) => (Fired[index / 64] & (1UL << (index % 64))) != 0;
    public float ImpactAt(int index) => ImpactTimes[index];
}

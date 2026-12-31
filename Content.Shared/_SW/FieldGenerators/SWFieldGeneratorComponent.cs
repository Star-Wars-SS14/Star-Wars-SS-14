using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._SW.FieldGenerators;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true), AutoGenerateComponentPause]
public sealed partial class SWFieldGeneratorComponent : Component
{
    [DataField, AutoNetworkedField] public bool Particle;
    [DataField, AutoNetworkedField] public bool Active;
    [DataField, AutoNetworkedField] public int Radius = 15;
    [AutoNetworkedField] public float StartRadius;
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan ResizeStart;

    /// <summary>Interpolated radius at the supplied entity-relative time.</summary>
    public float RadiusAt(TimeSpan now)
    {
        if (StartRadius <= 0f)
            return Radius;
        if (!Active)
            return StartRadius;
        var distance = (float) Math.Max(0d, (now - ResizeStart).TotalSeconds) * 4f;
        return StartRadius + Math.Clamp(Radius - StartRadius, -distance, distance);
    }

    /// <summary>Physical boundary radius, quantized to the nearest quarter tile.</summary>
    public float PhysicsRadiusAt(TimeSpan now) =>
        MathF.Round(RadiusAt(now) * 4f, MidpointRounding.AwayFromZero) / 4f;
    [DataField, AutoNetworkedField] public float Charge = 1000;
    [DataField] public bool Enabled;
    [DataField] public bool Depleted;
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan? LastHit;
    [AutoNetworkedField] public EntityUid? Boundary;
    public bool PvsActive;
    public TimeSpan? HideAt;
}

[RegisterComponent, NetworkedComponent]
public sealed partial class SWFieldEnergyProjectileComponent : Component;

[Serializable, NetSerializable]
public sealed class SWFieldImpactEvent : EntityEventArgs
{
    public NetEntity Generator;
    public Vector2 LocalPosition;
    public bool Heavy;

    public SWFieldImpactEvent(NetEntity generator, Vector2 localPosition, bool heavy)
    {
        Generator = generator;
        LocalPosition = localPosition;
        Heavy = heavy;
    }
}

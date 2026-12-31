using Content.Shared.Damage;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.Vehicle;

[RegisterComponent]
public sealed partial class SWVehicleRamComponent : Component
{
    [DataField] public float MinimumSpeed = 0.4f;
    [DataField] public float ShakeRange = 5f;
    [DataField] public float ShakeStrength = 0.12f;
    [DataField] public TimeSpan ImpactCooldown = TimeSpan.FromSeconds(1);
    [DataField] public DamageSpecifier Damage = new();
    [DataField] public SoundSpecifier ImpactSound = new SoundPathSpecifier("/Audio/_RMC14/Structures/metalhit.ogg");
    public TimeSpan NextImpact;
}

[RegisterComponent]
public sealed partial class SWVehicleRamTargetComponent : Component
{
    [DataField] public EntProtoId? Debris;
    [DataField] public int DebrisCount = 4;
}

using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._SW.FieldGenerators;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class SWFieldGeneratorComponent : Component
{
    [DataField, AutoNetworkedField] public bool Particle;
    [DataField, AutoNetworkedField] public bool Active;
    [DataField, AutoNetworkedField] public int Radius = 15;
    [DataField, AutoNetworkedField] public float Charge = 1000;
    public bool Enabled;
    public bool Depleted;
    public TimeSpan LastHit;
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

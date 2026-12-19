using System.Numerics;
using Content.Shared.Projectiles;
using Content.Shared.Trigger;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Reflect;
using Robust.Shared.GameStates;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;

namespace Content.Shared._SW.FieldGenerators;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SWFieldBoundaryComponent : Component
{
    [AutoNetworkedField] public EntityUid Generator;
    public readonly Dictionary<EntityUid, TimeSpan> Contacts = new();
    public TimeSpan NextPrune;
}

/// <summary>Prediction and server use the same collision filtering; charge is server-only.</summary>
public sealed class SWFieldBoundarySystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWFieldBoundaryComponent, PreventCollideEvent>(OnPreventCollide);
        SubscribeLocalEvent<SWFieldEnergyProjectileComponent, AttemptTriggerEvent>(OnEnergyTrigger);
    }

    private void OnEnergyTrigger(Entity<SWFieldEnergyProjectileComponent> ent, ref AttemptTriggerEvent args)
    {
        if (args.User is { } target && HasComp<SWFieldBoundaryComponent>(target))
            args.Cancelled = true;
    }
    private void OnPreventCollide(Entity<SWFieldBoundaryComponent> ent, ref PreventCollideEvent args)
    {
        if (!TryComp<SWFieldGeneratorComponent>(ent.Comp.Generator, out var generator) || !generator.Active || generator.Boundary != ent.Owner)
        {
            args.Cancelled = true;
            return;
        }

        var energy = HasComp<SWFieldEnergyProjectileComponent>(args.OtherEntity) ||
                     (HasComp<ProjectileComponent>(args.OtherEntity) &&
                      TryComp<ReflectiveComponent>(args.OtherEntity, out var reflective) &&
                      (reflective.Reflective & ReflectType.Energy) != 0);
        if (generator.Particle)
        {
            if (energy)
                args.Cancelled = true;
            return;
        }

        if (!energy)
        {
            args.Cancelled = true;
            return;
        }

        var radial = _transform.GetWorldPosition(args.OtherEntity) - _transform.GetWorldPosition(ent.Comp.Generator);
        var velocity = _physics.GetMapLinearVelocity(args.OtherEntity, args.OtherBody)
                     - _physics.GetMapLinearVelocity(ent.Comp.Generator);
        if (Vector2.Dot(radial, velocity) >= 0)
            args.Cancelled = true;
    }
}

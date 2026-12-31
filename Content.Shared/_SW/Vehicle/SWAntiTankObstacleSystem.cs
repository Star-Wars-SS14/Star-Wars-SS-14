using Content.Shared.Projectiles;
using Robust.Shared.Physics.Events;

namespace Content.Shared._SW.Vehicle;

public sealed class SWAntiTankObstacleSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWAntiTankObstacleComponent, PreventCollideEvent>(OnPreventCollide);
    }

    private void OnPreventCollide(Entity<SWAntiTankObstacleComponent> ent, ref PreventCollideEvent args)
    {
        if (!HasComp<SWVehicleComponent>(args.OtherEntity) && !HasComp<ProjectileComponent>(args.OtherEntity))
            args.Cancelled = true;
    }
}

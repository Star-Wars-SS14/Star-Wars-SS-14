using System.Numerics;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared._SW.ForceAbilities;
using Content.Shared.DoAfter;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Projectiles;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.ForceAbilities;

public sealed partial class SWForceLightSystem
{
    private static readonly EntProtoId ProjectStone = "SWForceProjectStone";
    private static readonly EntProtoId ProjectMetal = "SWForceProjectMetal";
    private const float ProjectRange = 8f;

    [Dependency] private readonly GunSystem _guns = default!;
    [Dependency] private readonly TurfSystem _turf = default!;

    private void InitializeProject()
    {
        SubscribeLocalEvent<MobStateComponent, SWForceProjectDoAfterEvent>(OnProjectComplete);
        SubscribeLocalEvent<SWForceDebrisComponent, ProjectileHitEvent>(OnProjectHit);
    }

    private void OnProject(SWForceProjectEvent args)
    {
        var user = args.Performer;
        if (args.Handled || !CanCast(user) || !TryGetProjectDirection(user, _transform.ToMapCoordinates(args.Target), out _) ||
            !_turf.TryGetTileRef(Transform(user).Coordinates, out var tile) || tile.Value.Tile.IsEmpty)
            return;

        var definition = _turf.GetContentTileDefinition(tile.Value);
        // Natural subfloors and planetary terrain produce rock. Constructed decking produces scrap.
        var stone = definition.Weather && (definition.IsSubFloor || definition.MapAtmosphere) && definition.ID != "Plating";
        var doAfter = new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(0.7),
            new SWForceProjectDoAfterEvent { Aim = GetNetCoordinates(args.Target), Stone = stone }, user)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
        };
        if (!_doAfter.TryStartDoAfter(doAfter))
            return;

        _fx.Play(stone ? SWForceEffect.ProjectStone : SWForceEffect.ProjectMetal, user, user, 0.7f);
        args.Handled = true;
    }

    private void OnProjectComplete(Entity<MobStateComponent> ent, ref SWForceProjectDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !CanCast(ent) ||
            !TryGetEntity(args.Aim.NetEntity, out var frame) || TerminatingOrDeleted(frame.Value) ||
            !TryGetProjectDirection(ent, _transform.ToMapCoordinates(new EntityCoordinates(frame.Value, args.Aim.Position)), out var direction))
            return;

        var projectile = Spawn(args.Stone ? ProjectStone : ProjectMetal, Transform(ent).Coordinates);
        var component = Comp<SWForceDebrisComponent>(projectile);
        component.Origin = _transform.GetMapCoordinates(ent);
        _guns.ShootProjectile(projectile, direction, Vector2.Zero, ent, ent, speed: 16f);
        args.Handled = true;
    }

    private bool TryGetProjectDirection(EntityUid user, MapCoordinates aim, out Vector2 direction)
    {
        var origin = _transform.GetMapCoordinates(user);
        direction = aim.Position - origin.Position;
        var distance = direction.LengthSquared();
        return origin.MapId == aim.MapId && distance is > 0.01f and <= ProjectRange * ProjectRange &&
            _interaction.InRangeUnobstructed(origin, aim, ProjectRange, predicate: entity => entity == user);
    }

    private void OnProjectHit(Entity<SWForceDebrisComponent> ent, ref ProjectileHitEvent args)
    {
        _fx.Play(SWForceEffect.Impact, args.Shooter ?? ent.Owner, args.Target);
    }

    private void UpdateProject()
    {
        var query = EntityQueryEnumerator<SWForceDebrisComponent>();
        while (query.MoveNext(out var uid, out var debris))
        {
            var current = _transform.GetMapCoordinates(uid);
            if (current.MapId != debris.Origin.MapId ||
                Vector2.DistanceSquared(current.Position, debris.Origin.Position) >= ProjectRange * ProjectRange)
                QueueDel(uid);
        }
    }
}

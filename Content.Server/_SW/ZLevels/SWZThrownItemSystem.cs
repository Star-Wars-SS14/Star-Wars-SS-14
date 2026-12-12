using System.Collections.Generic;
using System.Numerics;
using Content.Shared._SW.ZLevels;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Item;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Projectiles;
using Content.Shared.Throwing;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;

namespace Content.Server._SW.ZLevels;

/// <summary>Transfers ordinary thrown items through explicit openings to the next lower layer.</summary>
public sealed class SWZThrownItemSystem : EntitySystem
{
    [Dependency] private readonly MapLayerSystem _layers = default!;
    [Dependency] private readonly SharedMapSystem _maps = default!;
    [Dependency] private readonly SWZShaftSystem _shafts = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SharedContainerSystem _containers = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;
    [Dependency] private readonly TurfSystem _turf = default!;
    [Dependency] private readonly ThrownItemSystem _thrown = default!;
    [Dependency] private readonly ITileDefinitionManager _tiles = default!;

    // Remember the grid the throw began on: a hole has no tile for TryFindGridAt.
    private readonly Dictionary<EntityUid, (EntityUid Grid, ThrownItemComponent Throw)> _throws = new();
    private readonly List<EntityUid> _pending = new();

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(SharedPhysicsSystem));
        UpdatesBefore.Add(typeof(ThrownItemSystem));
        SubscribeLocalEvent<ItemComponent, StopThrowEvent>(OnStopped);
        SubscribeLocalEvent<ItemComponent, PreventCollideEvent>(OnPreventCollide);
    }

    /// <summary>Registers only a fresh throw initiated through the hand throw path.</summary>
    public void RegisterHandThrow(EntityUid uid, EntityUid user, ThrownItemComponent? previous)
    {
        if (!Eligible(uid) || !TryComp<ThrownItemComponent>(uid, out var current) ||
            current == previous || current.Landed || current.Thrower != user ||
            Transform(uid).GridUid is not { } grid || !HasComp<MapGridComponent>(grid))
            return;
        _throws[uid] = (grid, current);
    }

    private void OnStopped(Entity<ItemComponent> item, ref StopThrowEvent args) => _throws.Remove(item.Owner);

    private bool Eligible(EntityUid uid) =>
        !TerminatingOrDeleted(uid) && HasComp<ItemComponent>(uid) && !Transform(uid).Anchored && !_containers.IsEntityInContainer(uid) &&
        !HasComp<SWSwordThrowableComponent>(uid) && !HasComp<ProjectileComponent>(uid) &&
        !HasComp<VirtualItemComponent>(uid) && !HasComp<MobStateComponent>(uid) && !HasComp<MobThresholdsComponent>(uid);

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _pending.Clear();
        _pending.AddRange(_throws.Keys);
        foreach (var uid in _pending)
        {
            if (!_throws.TryGetValue(uid, out var tracked))
                continue;
            var grid = tracked.Grid;
            if (!Eligible(uid) || !TryComp<ThrownItemComponent>(uid, out var thrown) || thrown != tracked.Throw || thrown.Landed ||
                !TryComp<PhysicsComponent>(uid, out var body) || !TryComp<MapGridComponent>(grid, out var gridComp))
            {
                _throws.Remove(uid);
                continue;
            }
            var xform = Transform(uid);
            if (xform.MapID != Transform(grid).MapID || (xform.GridUid != null && xform.GridUid != grid))
            {
                _throws.Remove(uid);
                continue;
            }
            var position = _transform.GetMapCoordinates(uid);
            if (!TryDestination((grid, gridComp), position, out var destination))
                continue;

            // Remove tracking first: landing handlers may delete, move or rethrow the item.
            _throws.Remove(uid);
            _transform.SetMapCoordinates(uid, destination);
            _transform.AttachToGridOrMap(uid);
            _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);
            if (TerminatingOrDeleted(uid) || !TryComp<ThrownItemComponent>(uid, out var beforeLand) || beforeLand != thrown)
                continue;
            _thrown.LandComponent(uid, thrown, body, thrown.PlayLandSound);
            if (!TerminatingOrDeleted(uid) && TryComp<ThrownItemComponent>(uid, out var current) && current == thrown)
                _thrown.StopThrow(uid, current);
        }
    }

    private bool TryDestination(Entity<MapGridComponent> upperGrid, MapCoordinates position, out MapCoordinates destination)
    {
        destination = default;
        var cell = _maps.TileIndicesFor(upperGrid, position);
        var tile = _maps.GetTileRef(upperGrid, cell).Tile;
        var isRift = tile.IsEmpty && TryComp<SWZRiftAtmosphereComponent>(upperGrid, out var rift) && rift.Cells.Contains(cell);
        var isShaft = !tile.IsEmpty && tile.TypeId == _tiles[SWZExcavationSystem.OpenTile].TileId &&
                      _shafts.FindEnd(upperGrid, cell, -1) != null;
        if ((!isRift && !isShaft) || _maps.IsPaused(position.MapId) ||
            !_layers.TryOffsetLayer(position, -1, out destination) || _maps.IsPaused(destination.MapId) ||
            !_shafts.TryGetCell(destination, out var lowerGrid, out var lowerCell) ||
            (isShaft && _shafts.FindEnd(lowerGrid, lowerCell, 1) == null) ||
            _turf.IsTileBlocked(lowerGrid.Owner, lowerCell, CollisionGroup.Impassable, lowerGrid.Comp))
            return false;
        return true;
    }

    private void OnPreventCollide(Entity<ItemComponent> item, ref PreventCollideEvent args)
    {
        if (!_throws.TryGetValue(item.Owner, out var tracked) || !Eligible(item.Owner) ||
            !TryComp<ThrownItemComponent>(item, out var thrown) || thrown != tracked.Throw || thrown.Landed ||
            !TryComp<PhysicsComponent>(item, out var body) || !TryComp<MapGridComponent>(tracked.Grid, out var gridComp) ||
            MetaData(args.OtherEntity).EntityPrototype?.ID != "SWZRiftRailing" ||
            Transform(args.OtherEntity).GridUid != tracked.Grid || body.LinearVelocity.LengthSquared() < 0.001f)
            return;

        var current = _transform.GetMapCoordinates(item.Owner);
        if (current.MapId != Transform(tracked.Grid).MapID)
            return;
        var ahead = new MapCoordinates(current.Position + Vector2.Normalize(body.LinearVelocity) * 0.9f, current.MapId);
        if (TryDestination((tracked.Grid, gridComp), ahead, out _))
            args.Cancelled = true;
    }
}

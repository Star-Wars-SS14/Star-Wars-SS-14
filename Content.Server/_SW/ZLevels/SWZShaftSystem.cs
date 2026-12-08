using System.Numerics;
using Content.Shared._SW.ZLevels;
using Content.Shared.ActionBlocker;
using Content.Shared.Interaction;
using Content.Shared.Movement.Pulling.Components;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Server._SW.ZLevels;

public sealed class SWZShaftSystem : EntitySystem
{
    [Dependency] private readonly SWZStackSystem _stacks = default!;
    [Dependency] private readonly ITileDefinitionManager _tiles = default!;
    [Dependency] private readonly MapLayerSystem _layers = default!;
    [Dependency] private readonly SharedMapSystem _maps = default!;
    [Dependency] private readonly IMapManager _mapManager = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SharedInteractionSystem _interaction = default!;
    [Dependency] private readonly ActionBlockerSystem _blocker = default!;
    [Dependency] private readonly SharedContainerSystem _containers = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<SWZShaftEndComponent, InteractHandEvent>(OnClimb);
    }

    private void OnClimb(Entity<SWZShaftEndComponent> end, ref InteractHandEvent args)
    {
        if (!args.Handled && TryClimb(args.User, end))
            args.Handled = true;
    }

    public bool TryClimb(EntityUid user, Entity<SWZShaftEndComponent> end)
    {
        if (end.Comp.Direction is not (-1 or 1) || !CanTraverse(user, end.Owner))
            return false;

        var source = _transform.GetMapCoordinates(end.Owner);
        if (!_layers.TryOffsetLayer(source, end.Comp.Direction, out var destination) ||
            !TryGetCell(destination, out var grid, out var indices) ||
            FindEnd(grid, indices, -end.Comp.Direction) == null ||
            IsBlocked(destination))
            return false;

        var boundary = end.Comp.Direction < 0 ? source : destination;
        if (_stacks.CanExcavate(source.MapId) &&
            (!TryGetCell(boundary, out var upperGrid, out var upperTile) ||
             _maps.GetTileRef(upperGrid, upperTile).Tile.TypeId != _tiles[SWZExcavationSystem.OpenTile].TileId))
            return false;

        MoveAcross(user, destination);
        return true;
    }

    internal bool CanTraverse(EntityUid user, EntityUid entrance) =>
        !TerminatingOrDeleted(user) && !TerminatingOrDeleted(entrance) &&
        _blocker.CanMove(user) && _blocker.CanInteract(user, entrance) &&
        !_containers.IsEntityInContainer(user) &&
        (!TryComp<PullableComponent>(user, out var pulled) || !pulled.BeingPulled) &&
        (!TryComp<PullerComponent>(user, out var puller) || puller.Pulling == null) &&
        _interaction.InRangeUnobstructed(user, entrance);

    internal void MoveAcross(EntityUid user, MapCoordinates destination)
    {
        _transform.SetMapCoordinates(user, destination);
        _transform.AttachToGridOrMap(user);
        if (TryComp<PhysicsComponent>(user, out var body))
            _physics.SetLinearVelocity(user, Vector2.Zero, body: body);
    }

    internal bool HasFixedPassage(Entity<MapGridComponent> grid, Vector2i indices)
    {
        var entities = _maps.GetAnchoredEntitiesEnumerator(grid.Owner, grid.Comp, indices);
        while (entities.MoveNext(out var entity))
        {
            if (!TerminatingOrDeleted(entity.Value) && HasComp<SWZPassageEndComponent>(entity.Value))
                return true;
        }
        return false;
    }

    internal bool TryGetCell(MapCoordinates position, out Entity<MapGridComponent> grid, out Vector2i indices)
    {
        grid = default;
        indices = default;
        if (!_mapManager.TryFindGridAt(position, out var uid, out var component))
            return false;
        grid = (uid, component);
        indices = _maps.TileIndicesFor(grid, position);
        return !_maps.GetTileRef(grid, indices).Tile.IsEmpty;
    }

    internal EntityUid? FindEnd(Entity<MapGridComponent> grid, Vector2i indices, int direction)
    {
        var entities = _maps.GetAnchoredEntitiesEnumerator(grid.Owner, grid.Comp, indices);
        while (entities.MoveNext(out var entity))
        {
            if (!TerminatingOrDeleted(entity.Value) &&
                TryComp<SWZShaftEndComponent>(entity, out var end) && end.Direction == direction)
                return entity;
        }
        return null;
    }

    internal bool IsBlocked(MapCoordinates position, EntityUid? ignored = null)
    {
        var bounds = Box2.CenteredAround(position.Position, new Vector2(0.75f));
        var bodies = new System.Collections.Generic.HashSet<Entity<PhysicsComponent>>();
        _lookup.GetEntitiesIntersecting(position.MapId, bounds, bodies, LookupFlags.Static | LookupFlags.Dynamic);
        foreach (var entity in bodies)
        {
            if (entity.Owner == ignored || HasComp<MapGridComponent>(entity.Owner) ||
                HasComp<MapComponent>(entity.Owner) || TerminatingOrDeleted(entity.Owner))
                continue;
            if (entity.Comp.CanCollide)
                return true;
        }
        return false;
    }
}

using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Shared._SW.ZLevels;
using Content.Shared.Clothing.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Robust.Server.GameStates;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.ZLevels;

public sealed partial class SWZRiftSystem : EntitySystem
{
    [Dependency] private MapLayerSystem _layers = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SWZShaftSystem _shafts = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SWZPortalLightSystem _portalLights = default!;

    // Bake on the simulation thread; the PVS hook itself runs in parallel.
    private readonly Dictionary<ICommonSession, List<EntityUid>> _visible = new();
    private readonly HashSet<EntityUid> _found = new();
    private EntityQuery<TransformComponent> _transformQuery;

    public override void Initialize()
    {
        _transformQuery = GetEntityQuery<TransformComponent>();
        SubscribeLocalEvent<ExpandPvsEvent>(OnExpandPvs);
    }

    internal bool TryOpen(SWZStackPrototype definition, MapId surface) =>
        definition.Rift is { } bounds &&
        TryOpen(surface, bounds, definition.GridOrigin, definition.RiftCover, definition.RiftRailing);

    internal bool TryOpen(MapId surface, Box2 bounds, Vector2 gridOrigin, EntProtoId coverPrototype, EntProtoId railingPrototype)
    {
        if (bounds.Width is < 1 or > 8 || bounds.Height is < 1 or > 8 ||
            !_layers.TryOffsetLayer(new MapCoordinates(bounds.Center, surface), -1, out var lower) ||
            !_shafts.TryGetCell(new MapCoordinates(bounds.Center, surface), out var grid, out _))
            return false;

        var start = bounds.BottomLeft - gridOrigin;
        var size = bounds.Size;
        if (MathF.Round(start.X) != start.X || MathF.Round(start.Y) != start.Y ||
            MathF.Round(size.X) != size.X || MathF.Round(size.Y) != size.Y)
            return false;

        EntityUid? lowerGrid = null;
        var cells = new HashSet<Vector2i>();
        var cover = new List<EntityUid>();
        var rails = new List<(Vector2i Cell, Angle Angle)>();
        for (var dy = 0; dy < (int)size.Y; dy++)
            for (var dx = 0; dx < (int)size.X; dx++)
            {
                var cell = new Vector2i((int)start.X + dx, (int)start.Y + dy);
                var position = _maps.GridTileToWorld(grid.Owner, grid.Comp, cell);
                if (_maps.GetTileRef(grid, cell).Tile.IsEmpty ||
                    !_shafts.TryGetCell(new MapCoordinates(position.Position, lower.MapId), out var lowerCellGrid, out _) ||
                    (lowerGrid != null && lowerGrid != lowerCellGrid.Owner))
                    return false;
                lowerGrid = lowerCellGrid.Owner;

                // Never remove shafts, furniture or arbitrary entities to make an opening.
                var entities = _maps.GetAnchoredEntitiesEnumerator(grid.Owner, grid.Comp, cell);
                if (!entities.MoveNext(out var rock) ||
                    MetaData(rock.Value).EntityPrototype?.ID != coverPrototype.Id ||
                    entities.MoveNext(out _))
                    return false;
                cells.Add(cell);
                cover.Add(rock.Value);
            }

        foreach (var cell in cells)
        {
            for (var i = 0; i < 4; i++)
            {
                var step = i switch
                {
                    0 => new Vector2i(0, 1),
                    1 => new Vector2i(-1, 0),
                    2 => new Vector2i(0, -1),
                    _ => new Vector2i(1, 0),
                };
                var neighbor = cell + step;
                if (cells.Contains(neighbor))
                    continue;
                if (_maps.GetTileRef(grid, neighbor).Tile.IsEmpty)
                    return false;
                var blockedByRock = false;
                var entities = _maps.GetAnchoredEntitiesEnumerator(grid.Owner, grid.Comp, neighbor);
                while (entities.MoveNext(out var other))
                    blockedByRock |= MetaData(other.Value).EntityPrototype?.ID == coverPrototype.Id;
                if (!blockedByRock)
                    rails.Add((neighbor, Angle.FromDegrees(i * 90)));
            }
        }

        var riftAtmos = EnsureComp<SWZRiftAtmosphereComponent>(grid.Owner);
        riftAtmos.Cells.UnionWith(cells);

        foreach (var rock in cover)
            Del(rock);
        foreach (var cell in cells)
            _maps.SetTile(grid, cell, Tile.Empty);
        foreach (var (cell, angle) in rails)
        {
            var rail = Spawn(railingPrototype, _maps.GridTileToLocal(grid.Owner, grid.Comp, cell));
            _transform.SetLocalRotation(rail, angle);
        }

        var surfaceUid = _maps.GetMap(surface);
        var aperture = EnsureComp<SWZRiftComponent>(surfaceUid);
        aperture.Aperture = bounds;
        aperture.LowerMap = GetNetEntity(_maps.GetMap(lower.MapId));
        aperture.LowerGrid = lowerGrid;
        Dirty(surfaceUid, aperture);
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _visible.Clear();
        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is not { } viewer)
                continue;
            var visible = GetVisible(viewer);
            if (visible != null)
                _visible.Add(session, visible);
        }
    }

    private void OnExpandPvs(ref ExpandPvsEvent args)
    {
        if (!_visible.TryGetValue(args.Session, out var visible))
            return;
        // A spawned object can be deleted during the remainder of the simulation tick.
        // The PVS worker may only read the frozen simulation; do not mutate the cached list.
        foreach (var entity in visible)
        {
            if (_transformQuery.HasComp(entity))
                (args.Entities ??= new()).Add(entity);
        }
    }

    internal List<EntityUid>? GetVisible(EntityUid viewer)
    {
        if (TerminatingOrDeleted(viewer) || _containers.IsEntityInContainer(viewer))
            return null;
        var origin = _transform.GetMapCoordinates(viewer);
        if (!_maps.TryGetMap(origin.MapId, out var surface) || surface is not { } surfaceUid ||
            !TryComp<SWZRiftComponent>(surfaceUid, out var firstRift))
            return null;
        var firstNearest = Vector2.Clamp(origin.Position, firstRift.Aperture.BottomLeft, firstRift.Aperture.TopRight);
        if (Vector2.DistanceSquared(origin.Position, firstNearest) > SWZRiftComponent.ViewRange * SWZRiftComponent.ViewRange)
            return null;

        // Each position must be open through every preceding layer, not merely
        // inside the bounding box of the deepest opening.
        var chain = new List<(MapId Map, Box2 Area)>();
        var current = surfaceUid;
        List<EntityUid>? result = null;
        for (var depth = 0; depth < SWZRiftComponent.MaxViewDepth; depth++)
        {
            if (!TryComp<SWZRiftComponent>(current, out var rift) ||
                !TryGetEntity(rift.LowerMap, out var lower) ||
                !TryComp<MapComponent>(lower, out var lowerMap))
                break;

            var cycle = lowerMap.MapId == origin.MapId;
            foreach (var (map, _) in chain)
                cycle |= lowerMap.MapId == map;
            if (cycle)
                break;

            var area = rift.Aperture;
            var mapId = Transform(current).MapID;
            chain.Add((mapId, area));
            var nearest = Vector2.Clamp(origin.Position, area.BottomLeft, area.TopRight);
            if (Vector2.DistanceSquared(origin.Position, nearest) > SWZRiftComponent.ViewRange * SWZRiftComponent.ViewRange)
                break;
            var canSeeOpening = IsOpenAndVisible(ProjectIntoAperture(nearest, area));
            for (var y = area.Bottom + 0.5f; y < area.Top && !canSeeOpening; y++)
                for (var x = area.Left + 0.5f; x < area.Right && !canSeeOpening; x++)
                    canSeeOpening = IsOpenAndVisible(new Vector2(x, y));
            if (!canSeeOpening)
                break;

            result ??= new List<EntityUid>();
            result.Add(lower.Value);
            _found.Clear();
            // Preserve the existing first-level sprite interpolation margin.
            const float spriteMargin = 0.75f;
            var spriteArea = area.Enlarged(spriteMargin);
            _lookup.GetEntitiesIntersecting(lowerMap.MapId, spriteArea, _found, LookupFlags.Uncontained | LookupFlags.Approximate);
            foreach (var entity in _found)
            {
                if (TerminatingOrDeleted(entity) || _containers.IsEntityInContainer(entity))
                    continue;
                var at = _transform.GetMapCoordinates(entity);
                if (at.MapId != lowerMap.MapId)
                    continue;

                if (!area.Contains(at.Position))
                {
                    // Only unanchored actors and items get the margin, not terrain or machinery.
                    if (depth > 0 || Transform(entity).Anchored ||
                        (!HasComp<MobStateComponent>(entity) && !HasComp<ItemComponent>(entity)) ||
                        !spriteArea.Contains(at.Position))
                        continue;
                }

                // Test the visible part just inside the aperture, not a point behind its rim.
                if (!IsOpenAndVisible(ProjectIntoAperture(at.Position, area)))
                    continue;

                result.Add(entity);
                // Only direct, visible equipment: never recurse into inventories or storage.
                if (TryComp<InventoryComponent>(entity, out var inventory))
                {
                    var slots = _inventory.GetSlotEnumerator((entity, inventory));
                    const SlotFlags excluded = SlotFlags.POCKET | SlotFlags.IDCARD | SlotFlags.SUITSTORAGE | SlotFlags.PREVENTEQUIP;
                    while (slots.NextItem(out var item, out var slot))
                    {
                        if (slot.StripHidden || (slot.SlotFlags & excluded) != 0 ||
                            !TryComp<ClothingComponent>(item, out var clothing) ||
                            (clothing.Slots & slot.SlotFlags) == SlotFlags.NONE || TerminatingOrDeleted(item))
                            continue;
                        result.Add(item);
                    }
                }

                if (TryComp<HandsComponent>(entity, out var hands) && hands.ShowInHands)
                {
                    foreach (var item in _hands.EnumerateHeld((entity, hands)))
                    {
                        if (!TerminatingOrDeleted(item) && HasComp<ItemComponent>(item))
                            result.Add(item);
                    }
                }
            }
            // Point-light-only proxies may not be indexed as spatial entities.
            foreach (var (proxy, position) in _portalLights.ProxiesOn(lowerMap.MapId))
                if (area.Contains(position) && IsOpenAndVisible(position))
                    result.Add(proxy);
            // Use the grid validated while the rift was opened, even if its
            // tiles beneath the opening have since been removed.
            if (rift.LowerGrid is { } grid && !TerminatingOrDeleted(grid) &&
                HasComp<MapGridComponent>(grid) && Transform(grid).MapID == lowerMap.MapId)
                result.Add(grid);
            current = lower.Value;
        }
        return result;

        static Vector2 ProjectIntoAperture(Vector2 at, Box2 area)
        {
            const float edgeInset = 0.01f;
            return Vector2.Clamp(at, area.BottomLeft + new Vector2(edgeInset), area.TopRight - new Vector2(edgeInset));
        }

        bool IsOpenAndVisible(Vector2 at)
        {
            foreach (var (map, aperture) in chain)
            {
                if (!aperture.Contains(at) || HasFloor(map, at))
                    return false;
                // Check sight against opaque obstacles at every preceding level.
                if (!_interaction.InRangeUnobstructed(new MapCoordinates(origin.Position, map),
                        new MapCoordinates(at, map), SWZRiftComponent.ViewRange,
                        CollisionGroup.Opaque,
                        entity => entity == viewer || (map != origin.MapId && HasComp<MobStateComponent>(entity))))
                    return false;
            }
            return true;
        }

        bool HasFloor(MapId map, Vector2 at) =>
            _maps.TryFindGridAt(map, at, out var grid, out var gridComp) &&
            _maps.TryGetTileRef(grid, gridComp, at, out var tile) && !tile.Tile.IsEmpty;
    }
}

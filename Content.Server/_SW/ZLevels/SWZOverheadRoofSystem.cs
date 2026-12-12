using System;
using System.Collections.Generic;
using System.Linq;
using Content.Shared._SW.ZLevels;
using Content.Shared.Maps;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using static Robust.Shared.GameObjects.SharedMapSystem;

namespace Content.Server._SW.ZLevels;

/// <summary>Projects solid tiles down one level within the common stationary grid frame.</summary>
public sealed class SWZOverheadRoofSystem : EntitySystem
{
    [Dependency] private readonly MapLayerSystem _layers = default!;
    [Dependency] private readonly IMapManager _mapManager = default!;
    [Dependency] private readonly SharedMapSystem _maps = default!;
    [Dependency] private readonly SharedTransformSystem _transforms = default!;
    [Dependency] private readonly TurfSystem _turf = default!;

    private readonly HashSet<MapId> _rebuild = new();
    private readonly Dictionary<MapId, HashSet<Vector2i>> _edits = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<TileChangedEvent>(OnTiles);
        SubscribeLocalEvent<GridStartupEvent>(ev => OnGridChanged(ev.EntityUid));
        SubscribeLocalEvent<GridRemovalEvent>(ev => OnGridChanged(ev.EntityUid));
        SubscribeLocalEvent<MapRemovedEvent>(OnMapRemoved, after: [typeof(MapLayerSystem)]);
    }

    internal void Rebuild(MapId map) => _rebuild.Add(map);

    private void OnMapRemoved(MapRemovedEvent ev)
    {
        _rebuild.Remove(ev.MapId);
        _edits.Remove(ev.MapId);
        // Unregistration can leave a surviving member without a ceiling.
        var roofs = AllEntityQuery<SWZOverheadRoofComponent, TransformComponent>();
        while (roofs.MoveNext(out _, out var xform))
            if (xform.MapID != ev.MapId && !TryNeighbor(xform.MapID, 1, out _))
                Rebuild(xform.MapID);
    }

    private void OnGridChanged(EntityUid grid)
    {
        var map = Transform(grid).MapID;
        if (TryNeighbor(map, 1, out _))
            Rebuild(map);
        if (TryNeighbor(map, -1, out var lower))
            Rebuild(lower);
    }

    private bool TryNeighbor(MapId map, int step, out MapId neighbor)
    {
        var found = _layers.TryOffsetLayer(new MapCoordinates(default, map), step, out var destination);
        neighbor = destination.MapId;
        return found;
    }

    private void OnTiles(ref TileChangedEvent ev)
    {
        var map = Transform(ev.Entity.Owner).MapID;
        if (TryNeighbor(map, 1, out _))
            QueueCells(map, ev.Changes, lowerSurface: true);
        if (TryNeighbor(map, -1, out var lower))
            QueueCells(lower, ev.Changes, lowerSurface: false);
    }

    private bool IsCover(Tile tile) => !tile.IsEmpty && !_turf.IsSpace(tile);

    private void QueueCells(MapId map, TileChangedEntry[] changes, bool lowerSurface)
    {
        foreach (var change in changes)
        {
            if (lowerSurface ? !change.EmptyChanged : IsCover(change.OldTile) == IsCover(change.NewTile))
                continue;
            if (!_edits.TryGetValue(map, out var cells))
                _edits.Add(map, cells = new HashSet<Vector2i>());
            cells.Add(change.GridIndices);
        }
    }

    public override void Update(float frameTime)
    {
        foreach (var map in _rebuild)
            Refresh(map, null);
        foreach (var (map, cells) in _edits)
            if (!_rebuild.Contains(map))
                Refresh(map, cells);
        _rebuild.Clear();
        _edits.Clear();
    }

    private void Refresh(MapId map, HashSet<Vector2i>? cells)
    {
        if (!_maps.MapExists(map))
            return;
        var upperGrids = TryNeighbor(map, 1, out var upper)
            ? _mapManager.GetAllGrids(upper).Where(IsAlignedUnitGrid).ToArray()
            : Array.Empty<Entity<MapGridComponent>>();
        foreach (var grid in _mapManager.GetAllGrids(map))
        {
            var covering = IsAlignedUnitGrid(grid)
                ? upperGrids.Where(above =>
                    _transforms.GetWorldPosition(above.Owner) == _transforms.GetWorldPosition(grid.Owner)).ToArray()
                : Array.Empty<Entity<MapGridComponent>>();
            if (covering.Length == 0)
            {
                RemComp<SWZOverheadRoofComponent>(grid.Owner);
                continue;
            }

            TryComp(grid.Owner, out SWZOverheadRoofComponent? previous);
            var coverage = cells == null ? new Dictionary<Vector2i, ulong>() : previous?.Coverage ?? new();
            var changed = false;
            var indices = cells as IEnumerable<Vector2i> ??
                          _maps.GetAllTiles(grid.Owner, grid.Comp).Select(tile => tile.GridIndices);
            foreach (var cell in indices)
            {
                var covered = !_maps.GetTileRef(grid, cell).Tile.IsEmpty &&
                              covering.Any(above => IsCover(_maps.GetTileRef(above, cell).Tile));
                var (chunk, bit) = SWZOverheadRoofComponent.GetAddress(cell);
                coverage.TryGetValue(chunk, out var oldMask);
                var mask = covered ? oldMask | bit : oldMask & ~bit;
                if (oldMask == mask)
                    continue;
                changed = true;
                if (mask == 0)
                    coverage.Remove(chunk);
                else
                    coverage[chunk] = mask;
            }

            if (coverage.Count == 0)
            {
                RemComp<SWZOverheadRoofComponent>(grid.Owner);
                continue;
            }

            if (cells == null || changed)
            {
                var roof = previous ?? EnsureComp<SWZOverheadRoofComponent>(grid.Owner);
                roof.Coverage = coverage;
                Dirty(grid.Owner, roof);
            }
        }
    }

    private bool IsAlignedUnitGrid(Entity<MapGridComponent> grid) =>
        !TerminatingOrDeleted(grid.Owner) && grid.Comp.TileSize == 1 &&
        Math.Abs(_transforms.GetWorldRotation(grid.Owner).Theta) < 0.0001;
}

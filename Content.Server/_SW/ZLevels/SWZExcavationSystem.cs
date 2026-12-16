using System;
using Content.Shared._SW.ZLevels;
using Content.Shared.ActionBlocker;
using Content.Shared.Burial.Components;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.ZLevels;

/// <summary>
/// Opens or seals a boundary between adjacent maps without manually linked endpoints.
/// The upper tile is the boundary; interactable markers are generated on both sides.
/// </summary>
public sealed class SWZExcavationSystem : EntitySystem
{
    private static readonly EntProtoId Down = "SWZShaftDown";
    private static readonly EntProtoId Up = "SWZShaftUp";
    internal const string OpenTile = "SWZFloorAsteroidSandDug";

    [Dependency] private readonly SWZStackSystem _stacks = default!;
    [Dependency] private readonly SWZShaftSystem _shafts = default!;
    [Dependency] private readonly MapLayerSystem _layers = default!;
    [Dependency] private readonly SharedMapSystem _maps = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SharedInteractionSystem _interaction = default!;
    [Dependency] private readonly ActionBlockerSystem _blocker = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedDoAfterSystem _doAfter = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly ITileDefinitionManager _tiles = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<ShovelComponent, SWZShovelInteractEvent>(OnShovel);
        SubscribeLocalEvent<ShovelComponent, SWZDigDoAfterEvent>(OnDig);
    }

    private void OnShovel(Entity<ShovelComponent> tool, ref SWZShovelInteractEvent ev)
    {
        var args = ev.Interaction;
        if (args.Handled || !args.CanReach)
            return;

        var position = args.Target is { } target
            ? _transform.GetMapCoordinates(target)
            : _transform.ToMapCoordinates(args.ClickLocation);
        if (!_stacks.CanExcavate(position.MapId) ||
            !_layers.TryGetLayer(position.MapId, out _, out var level) ||
            !_shafts.TryGetCell(position, out var grid, out var tile))
            return;

        SWZDigAction action;
        if (args.Target is { } excavated && HasComp<SWZSoilComponent>(excavated) && level < 0)
            action = SWZDigAction.ClearSoil;
        else if (args.Target == null)
            action = SWZDigAction.Open;
        else if (level == 0 && TryComp<SWZShaftEndComponent>(args.Target, out var end) && end.Direction == -1)
            action = SWZDigAction.Seal;
        else
            return;

        var cell = _maps.GridTileToWorld(grid.Owner, grid.Comp, tile);
        if (action != SWZDigAction.ClearSoil &&
            (!TryBoundary(cell, out var upper, out var upperGrid, out var upperTile, out _) ||
             !HasExpectedTerrain(upper.MapId, upperGrid, upperTile, action) ||
             action == SWZDigAction.Seal && cell.MapId != upper.MapId))
            return;

        var work = new DoAfterArgs(EntityManager, args.User, TimeSpan.FromSeconds(1.5),
            new SWZDigDoAfterEvent(cell, action), tool, target: args.Target, used: tool)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            CancelDuplicate = false,
        };
        args.Handled = _doAfter.TryStartDoAfter(work);
    }

    private void OnDig(Entity<ShovelComponent> tool, ref SWZDigDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !_hands.IsHolding(args.User, tool.Owner) ||
            !_blocker.CanInteract(args.User, args.Target) ||
            !_stacks.CanExcavate(args.Cell.MapId))
            return;

        var user = args.User;
        if (args.Target is { } uid)
        {
            if (TerminatingOrDeleted(uid) || !_interaction.InRangeUnobstructed(args.User, uid))
                return;
        }
        else if (!_interaction.InRangeUnobstructed(_transform.GetMapCoordinates(args.User), args.Cell,
                     predicate: ignored => ignored == user))
        {
            return;
        }

        args.Handled = true;
        if (args.Action == SWZDigAction.ClearSoil)
        {
            if (args.Target is { } soil && HasComp<SWZSoilComponent>(soil))
                Del(soil);
            return;
        }

        if (!TryChangeBoundary(args.Cell, args.Action))
            _popup.PopupEntity(Loc.GetString("sw-zlevels-shaft-blocked"), args.User, args.User);
    }

    /// <summary>
    /// Server-side terrain mutation. Callers providing player input must validate reach and tool.
    /// The expected before-state prevents parallel actions from undoing each other.
    /// </summary>
    public bool TryChangeBoundary(MapCoordinates source, SWZDigAction action)
    {
        if (action is not (SWZDigAction.Open or SWZDigAction.Seal) ||
            !TryBoundary(source, out var upper, out var upperGrid, out var upperTile, out var lower) ||
            !_shafts.TryGetCell(lower, out var lowerGrid, out var lowerTile) ||
            _shafts.HasFixedPassage(upperGrid, upperTile) || _shafts.HasFixedPassage(lowerGrid, lowerTile))
            return false;

        var above = _shafts.FindEnd(upperGrid, upperTile, -1);
        var below = _shafts.FindEnd(lowerGrid, lowerTile, 1);
        var soil = FindSoil(lowerGrid, lowerTile);

        if (action == SWZDigAction.Open)
        {
            var original = _maps.GetTileRef(upperGrid, upperTile).Tile;
            if (!CanDig(upper.MapId, original) || above != null || below != null ||
                _shafts.IsBlocked(upper) || _shafts.IsBlocked(lower, soil))
                return false;

            _maps.SetTile(upperGrid, upperTile, new Tile(_tiles[OpenTile].TileId));
            if (soil is { } clear)
                Del(clear);
            var end = Spawn(Down, _maps.GridTileToLocal(upperGrid.Owner, upperGrid.Comp, upperTile));
            Comp<SWZShaftEndComponent>(end).OriginalSurface = original;
            Spawn(Up, _maps.GridTileToLocal(lowerGrid.Owner, lowerGrid.Comp, lowerTile));
            return true;
        }

        if (source.MapId != upper.MapId || !MatchesTile(upperGrid, upperTile, OpenTile) ||
            above is not { } topEnd || below is not { } bottomEnd ||
            !TryComp<SWZShaftEndComponent>(topEnd, out var marker) || marker.OriginalSurface is not { } restored ||
            _shafts.IsBlocked(upper) || _shafts.IsBlocked(lower))
            return false;

        _maps.SetTile(upperGrid, upperTile, restored);
        Del(topEnd);
        Del(bottomEnd);
        return true;
    }

    private bool TryBoundary(MapCoordinates source, out MapCoordinates upper, out Entity<MapGridComponent> upperGrid,
        out Vector2i upperTile, out MapCoordinates lower)
    {
        upper = lower = default;
        upperGrid = default;
        upperTile = default;
        if (!_stacks.CanExcavate(source.MapId) || !_layers.TryGetLayer(source.MapId, out _, out var level) ||
            level is not (0 or -1))
            return false;

        upper = source;
        if (level == -1 && !_layers.TryOffsetLayer(source, 1, out upper))
            return false;
        if (!_shafts.TryGetCell(upper, out upperGrid, out upperTile))
            return false;

        upper = _maps.GridTileToWorld(upperGrid.Owner, upperGrid.Comp, upperTile);
        return _layers.TryOffsetLayer(upper, -1, out lower);
    }

    private bool HasExpectedTerrain(MapId map, Entity<MapGridComponent> grid, Vector2i indices, SWZDigAction action) =>
        action == SWZDigAction.Open
            ? CanDig(map, _maps.GetTileRef(grid, indices).Tile)
            : MatchesTile(grid, indices, OpenTile);

    private bool CanDig(MapId map, Tile tile) => !tile.IsEmpty && _stacks.CanOpenTerrain(map, _tiles[tile.TypeId].ID);

    private bool MatchesTile(Entity<MapGridComponent> grid, Vector2i tile, string expected) =>
        _maps.GetTileRef(grid, tile).Tile.TypeId == _tiles[expected].TileId;

    private EntityUid? FindSoil(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var entities = _maps.GetAnchoredEntitiesEnumerator(grid.Owner, grid.Comp, tile);
        while (entities.MoveNext(out var entity))
        {
            if (!TerminatingOrDeleted(entity.Value) && HasComp<SWZSoilComponent>(entity))
                return entity;
        }
        return null;
    }
}

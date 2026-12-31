using System.Numerics;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Maps;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Client._SW.Sandbox;

/// <summary>Local sandbox visualization of roofed, non-space tiles.</summary>
public sealed class SWSandboxRoofOverlay : Overlay
{
    private readonly IEntityManager _entities;
    private readonly SharedMapSystem _map;
    private readonly SharedTransformSystem _transform;
    private readonly SharedRoofSystem _roof;
    private readonly TurfSystem _turf;
    private readonly EntityLookupSystem _lookup;
    private List<Entity<MapGridComponent>> _grids = new();
    private static readonly Color Fill = new(0.1f, 0.75f, 1f, 0.18f);

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public SWSandboxRoofOverlay(IEntityManager entities)
    {
        _entities = entities;
        _map = entities.System<SharedMapSystem>();
        _transform = entities.System<SharedTransformSystem>();
        _roof = entities.System<SharedRoofSystem>();
        _turf = entities.System<TurfSystem>();
        _lookup = entities.System<EntityLookupSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        _grids.Clear();
        _map.FindGridsIntersecting(args.MapId, args.WorldAABB, ref _grids, approx: true, includeMap: true);
        foreach (var grid in _grids)
        {
            var implicitRoof = _entities.HasComponent<ImplicitRoofComponent>(grid.Owner);
            var hasRoof = _entities.TryGetComponent(grid.Owner, out RoofComponent? roof);
            if (!implicitRoof && !hasRoof)
                continue;

            var handle = args.WorldHandle;
            handle.SetTransform(_transform.GetWorldMatrix(grid.Owner));
            var tiles = _map.GetTilesIntersecting(grid.Owner, grid, args.WorldAABB);
            while (tiles.MoveNext(out var tile))
            {
                if (_turf.IsSpace(tile) || (!implicitRoof && !_roof.IsRooved((grid.Owner, grid.Comp, roof!), tile.GridIndices)))
                    continue;

                var bounds = _lookup.GetLocalBounds(tile, grid.Comp.TileSize);
                handle.DrawRect(bounds, Fill);
            }
        }
        args.WorldHandle.SetTransform(Matrix3x2.Identity);
    }
}

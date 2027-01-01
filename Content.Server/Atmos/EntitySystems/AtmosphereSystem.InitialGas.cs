//SW start
using Content.Server.Atmos.Components;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Robust.Shared.Map.Components;

namespace Content.Server.Atmos.EntitySystems;

public sealed partial class AtmosphereSystem
{
    /// <summary>Seeds the enclosed cells of a freshly loaded terrain grid, without changing its exterior atmosphere.</summary>
    internal void SeedInitialGridGas(Entity<MapGridComponent> grid, GasMixture mixture)
    {
        if (!TryComp<GridAtmosphereComponent>(grid, out var atmos) ||
            !TryComp<GasTileOverlayComponent>(grid, out var overlay))
            return;

        RebuildGridTiles((grid.Owner, atmos, overlay, grid.Comp, Transform(grid)));
        foreach (var tile in atmos.Tiles.Values)
        {
            if (tile.Air is not { Immutable: false } air)
                continue;
            air.Clear();
            Merge(air, mixture);
            air.Temperature = mixture.Temperature;
        }
    }
}
//SW end

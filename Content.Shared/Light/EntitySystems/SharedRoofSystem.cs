using System.Diagnostics.Contracts;
//SW start
using Content.Shared._SW.ZLevels;
//SW end
using Content.Shared.Light.Components;
using Content.Shared.Maps;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Shared.Light.EntitySystems;

/// <summary>
/// Handles the roof flag for tiles that gets used for the RoofOverlay.
/// </summary>
public abstract class SharedRoofSystem : EntitySystem
{
    [Dependency] private readonly EntityLookupSystem _lookup = default!;

    private HashSet<Entity<IsRoofComponent>> _roofSet = new();

    //SW start
    /// <summary>Includes explicitly authored roofs and cover from the next Z-level.</summary>
    //SW end
    [Pure]
    //SW start
    public bool IsRooved(Entity<MapGridComponent, RoofComponent?> grid, Vector2i index) =>
        GetColor(grid, index) != null;

    [Pure]
    public Color? GetColor(Entity<MapGridComponent, RoofComponent?> grid, Vector2i index)
    //SW end
    {
        //SW start
        if (grid.Comp2 is { } roof)
        {
            var (chunk, bit) = SWZOverheadRoofComponent.GetAddress(index);
            if (roof.Data.TryGetValue(chunk, out var mask) && (mask & bit) != 0)
                return roof.Color;
        //SW end

            //SW start
            _roofSet.Clear();
            _lookup.GetLocalEntitiesIntersecting(grid.Owner, index, _roofSet);
            foreach (var entry in _roofSet)
                if (entry.Comp.Enabled)
                    return entry.Comp.Color ?? roof.Color;
            //SW end
        }

        //SW start
        return TryComp<SWZOverheadRoofComponent>(grid.Owner, out var overhead) && overhead.Covers(index)
            ? Color.Black
            : null;
        //SW end
    }

    public void SetRoof(Entity<MapGridComponent?, RoofComponent?> grid, Vector2i index, bool value)
    {
        if (!Resolve(grid, ref grid.Comp1, ref grid.Comp2, false))
            return;

        var chunkOrigin = SharedMapSystem.GetChunkIndices(index, RoofComponent.ChunkSize);
        var roof = grid.Comp2;

        if (!roof.Data.TryGetValue(chunkOrigin, out var chunkData))
        {
            // No value to remove so leave it.
            if (!value)
            {
                return;
            }

            chunkData = 0;
        }

        var chunkRelative = SharedMapSystem.GetChunkRelative(index, RoofComponent.ChunkSize);
        var bitFlag = (ulong) 1 << (chunkRelative.X + chunkRelative.Y * RoofComponent.ChunkSize);

        if (value)
        {
            // Already set
            if ((chunkData & bitFlag) == bitFlag)
                return;

            chunkData |= bitFlag;
        }
        else
        {
            // Not already set
            if ((chunkData & bitFlag) == 0x0)
                return;

            chunkData &= ~bitFlag;
        }

        roof.Data[chunkOrigin] = chunkData;
        Dirty(grid.Owner, roof);
    }
}

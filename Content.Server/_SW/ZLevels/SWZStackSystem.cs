using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Shared._SW.ZLevels;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;

namespace Content.Server._SW.ZLevels;

/// <summary>Loads all members of an opt-in stack before making any layer playable.</summary>
public sealed class SWZStackSystem : EntitySystem
{
    [Dependency] private readonly MapLoaderSystem _loader = default!;
    [Dependency] private readonly SharedMapSystem _maps = default!;
    [Dependency] private readonly MapLayerSystem _layers = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    private readonly Dictionary<MapId, SWZStackPrototype> _definitions = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<SharedMapSystem.MapRemovedEvent>(ev => _definitions.Remove(ev.MapId));
    }

    public bool TryLoad(SWZStackPrototype definition, out MapId root)
    {
        root = MapId.Nullspace;
        if (definition.Levels.Count is < 2 or > 16 || !definition.Levels.ContainsKey(0))
            return false;

        // Keep partially loaded instances paused and roll back only the maps
        // created by this call, never previously running maps.
        var loaded = new Dictionary<int, MapId>();
        var complete = false;
        try
        {
            foreach (var (z, path) in definition.Levels)
            {
                if (!_loader.TryLoadMap(path, out var map, out var grids,
                        DeserializationOptions.Default with { InitializeMaps = false }))
                    return false;

                loaded.Add(z, map.Value.Comp.MapId);
                // The first supported arrangement has one stationary unit grid
                // per map, with no offset or rotation in the stack's XY frame.
                if (grids.Count != 1)
                    return false;
                foreach (var grid in grids)
                {
                    if (grid.Comp.TileSize != 1 ||
                        _transform.GetWorldPosition(grid.Owner) != Vector2.Zero ||
                        Math.Abs(_transform.GetWorldRotation(grid.Owner).Theta) > 0.0001 ||
                        !Transform(grid.Owner).MapID.Equals(map.Value.Comp.MapId))
                        return false;
                }
            }

            var surface = loaded[0];
            foreach (var (z, map) in loaded)
            {
                if (z != 0 && !_layers.TryAddLayer(surface, z, map))
                    return false;
            }

            _definitions.Add(surface, definition);
            foreach (var map in loaded.Values)
                _maps.InitializeMap(map);

            root = surface;
            complete = true;
            return true;
        }
        finally
        {
            if (!complete)
            {
                foreach (var map in loaded.Values)
                    _maps.DeleteMap(map);
            }
        }
    }

    public bool CanExcavate(MapId map) =>
        _layers.TryGetLayer(map, out var root, out _) &&
        _definitions.TryGetValue(root, out var definition) &&
        definition.Excavation;
}

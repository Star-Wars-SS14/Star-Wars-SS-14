using System;
using System.Collections.Generic;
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

    [Dependency] private readonly SWZLayerNavigationSystem _navigation = default!;

    private readonly Dictionary<MapId, SWZStackPrototype> _definitions = new();
    private readonly Dictionary<MapId, List<MapId>> _ownedLayers = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<MapRemovedEvent>(OnMapRemoved);
    }

    private void OnMapRemoved(MapRemovedEvent args)
    {
        _definitions.Remove(args.MapId);
        if (!_ownedLayers.Remove(args.MapId, out var members))
            return;

        foreach (var member in members)
            _maps.QueueDeleteMap(member);
    }

    public bool TryLoad(SWZStackPrototype definition, out MapId root) =>
        TryLoadInternal(definition, null, out root);

    public bool TryAttach(SWZStackPrototype definition, MapId surface) =>
        TryLoadInternal(definition, surface, out _);

    private bool TryLoadInternal(SWZStackPrototype definition, MapId? existingSurface, out MapId root)
    {
        root = MapId.Nullspace;
        if (definition.Levels.Count is < 1 or > 16)
            return false;

        if (existingSurface is { } existing)
        {
            if (definition.Levels.ContainsKey(0) ||
                !_maps.MapExists(existing) || _definitions.ContainsKey(existing))
                return false;
        }
        else if (definition.Levels.Count < 2 || !definition.Levels.ContainsKey(0))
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
                // per map, with the same authored origin and no rotation.
                if (grids.Count != 1)
                    return false;
                foreach (var grid in grids)
                {
                    if (grid.Comp.TileSize != 1 ||
                        _transform.GetWorldPosition(grid.Owner) != definition.GridOrigin ||
                        Math.Abs(_transform.GetWorldRotation(grid.Owner).Theta) > 0.0001 ||
                        !Transform(grid.Owner).MapID.Equals(map.Value.Comp.MapId))
                        return false;
                }
            }

            var surface = existingSurface ?? loaded[0];
            foreach (var (z, map) in loaded)
            {
                if (z != 0 && !_layers.TryAddLayer(surface, z, map))
                    return false;
            }

            _definitions.Add(surface, definition);
            var members = new List<MapId>();
            foreach (var (z, map) in loaded)
            {
                if (z != 0)
                    members.Add(map);
            }
            _ownedLayers.Add(surface, members);
            foreach (var map in loaded.Values)
                _maps.InitializeMap(map);

            _navigation.Register(members, editing: false);
            _navigation.Register([surface], editing: false);
            root = surface;
            complete = true;
            return true;
        }
        finally
        {
            if (!complete)
            {
                if (existingSurface is { } surface)
                {
                    _definitions.Remove(surface);
                    _ownedLayers.Remove(surface);
                }
                foreach (var map in loaded.Values)
                    _maps.DeleteMap(map);
            }
        }
    }

    public bool CanExcavate(MapId map) =>
        _layers.TryGetLayer(map, out var root, out _) &&
        _definitions.TryGetValue(root, out var definition) &&
        definition.Excavation;

    public bool CanOpenTerrain(MapId map, string tileId) =>
        _layers.TryGetLayer(map, out var root, out _) &&
        _definitions.TryGetValue(root, out var definition) &&
        definition.Excavation &&
        definition.ExcavatableSurfaceTiles.Contains(tileId);
}

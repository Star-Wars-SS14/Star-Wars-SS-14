using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server.Mapping;
using Content.Shared._SW.ZLevels;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._SW.ZLevels;

/// <summary>Loads disposable, paused authoring maps without gameplay mutations or generated fixtures.</summary>
public sealed class SWZAuthoringSystem : EntitySystem
{
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly MapLoaderSystem _loader = default!;
    [Dependency] private readonly SharedMapSystem _maps = default!;
    [Dependency] private readonly MapLayerSystem _layers = default!;
    [Dependency] private readonly SWZLayerNavigationSystem _navigation = default!;
    [Dependency] private readonly MappingSystem _mapping = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    [Dependency] private readonly SWZDraftSystem _drafts = default!;

    internal bool TryLoad(SWZStackPrototype definition, out MapCoordinates entry, NetUserId? owner = null)
    {
        entry = default;
        var paths = new Dictionary<int, ResPath>(definition.Levels);
        if (definition.SurfaceGameMap is { } gameplay)
        {
            if (!_prototypes.TryIndex(gameplay, out var prototype) || !paths.TryAdd(0, prototype.MapPath))
                return false;
        }
        if (paths.Count is < 2 or > 16 || !paths.ContainsKey(0))
            return false;

        var loaded = new Dictionary<int, MapId>();
        var complete = false;
        try
        {
            var options = DeserializationOptions.Default with { InitializeMaps = false, StoreYamlUids = true };
            foreach (var (level, path) in paths)
            {
                if (!_loader.TryLoadMap(path, out var map, out var grids, options))
                    return false;
                loaded.Add(level, map.Value.Comp.MapId);
                if (level != 0 && grids.Count != 1 || !grids.Any(grid =>
                        grid.Comp.TileSize == 1 &&
                        _transform.GetWorldPosition(grid.Owner) == definition.GridOrigin &&
                        Math.Abs(_transform.GetWorldRotation(grid.Owner).Theta) < 0.0001))
                    return false;
            }

            var root = loaded[0];
            foreach (var (level, map) in loaded)
            {
                if (level != 0 && !_layers.TryAddLayer(root, level, map))
                    return false;
            }

            if (owner is { } user)
            {
                if (!_drafts.Register(user, loaded))
                    return false;
            }
            else
                _navigation.Register(loaded.Values, editing: true);
            foreach (var (level, map) in loaded)
                _mapping.ToggleAutosave(map, paths[level].FilenameWithoutExtension);

            var position = definition.Rift?.Center ??
                           (definition.Entrances.Count > 0 ? definition.Entrances[0] : definition.GridOrigin + Vector2.One);
            entry = new MapCoordinates(position, root);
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
}

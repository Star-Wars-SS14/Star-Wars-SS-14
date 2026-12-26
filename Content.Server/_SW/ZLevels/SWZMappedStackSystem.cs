using System;
using System.Collections.Generic;
using Content.Server.Atmos.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.Station.Systems;
using Content.Shared._SW.ZLevels;
using Content.Shared.Atmos;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.ZLevels;

/// <summary>Attaches authored underground maps to opted-in gameplay map prototypes.</summary>
public sealed partial class SWZMappedStackSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SWZStackSystem _stacks = default!;
    [Dependency] private SWZExcavationSystem _excavation = default!;
    [Dependency] private MapLayerSystem _layers = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;

    [Dependency] private SWZRiftSystem _rift = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<PostGameMapLoad>(OnMapLoaded, before: [typeof(ServerStationSystem)]);
    }

    // Shared lookup keeps map load defaults and attachment selection in sync.
    public static SWZStackPrototype? FindDefinition(IPrototypeManager prototypes, string gameMapId)
    {
        foreach (var definition in prototypes.EnumeratePrototypes<SWZStackPrototype>())
            if (definition.SurfaceGameMap?.Id == gameMapId)
                return definition;
        return null;
    }

    private void OnMapLoaded(PostGameMapLoad args)
    {
        if (args.IsZDraft)
            return; // This test round already loaded its entire authoring stack.
        if (FindDefinition(_prototypes, args.GameMap.ID) is { } definition)
        {
            var alignedSurface = false;
            foreach (var grid in args.Grids)
            {
                if (TryComp<MapGridComponent>(grid, out var component) && component.TileSize == 1 &&
                    _transform.GetWorldPosition(grid) == definition.GridOrigin &&
                    Math.Abs(_transform.GetWorldRotation(grid).Theta) < 0.0001)
                {
                    alignedSurface = true;
                    break;
                }
            }

            if (!alignedSurface)
            {
                Log.Warning($"Could not attach Z stack {definition.ID} to {args.GameMap.ID}: surface needs a unit grid at {definition.GridOrigin} with zero world rotation.");
                return;
            }
            if (!_stacks.TryAttach(definition, args.Map))
            {
                Log.Warning($"Could not attach Z stack {definition.ID} to {args.GameMap.ID}: a lower level could not be loaded or aligned.");
                return;
            }

            // The mine has its own air; it does not link atmosphere simulation
            // to the surface or change the planet's existing atmospheric rules.
            var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
            air.SetMoles(Gas.Oxygen, Atmospherics.MolesCellStandard * 0.21f);
            air.SetMoles(Gas.Nitrogen, Atmospherics.MolesCellStandard * 0.79f);
            foreach (var z in definition.Levels.Keys)
            {
                if (!_layers.TryOffsetLayer(new MapCoordinates(default, args.Map), z, out var layer))
                    continue;

                _atmos.SetMapAtmosphere(_maps.GetMap(layer.MapId), false, air);
                foreach (var grid in _maps.GetAllGrids(layer.MapId))
                {
                    _atmos.SeedInitialGridGas(grid, air);
                    // Station creation uses explicit BecomesStation IDs; unmarked grids remain decorative.
                    args.AddStackGrid(grid.Owner);
                }
            }

            foreach (var entrance in definition.Entrances)
            {
                if (!_excavation.TryChangeBoundary(new MapCoordinates(entrance, args.Map), SWZDigAction.Open))
                    Log.Warning($"Could not open authored shaft at {entrance} for {definition.ID}.");
            }
            // Opening an upper rift validates that the lower floor exists. Open
            // from highest to lowest Z regardless of prototype dictionary order.
            var riftLevels = new List<int>(definition.AdditionalRifts.Keys);
            if (riftLevels.Remove(0))
                Log.Warning($"Ignoring additional rift at Z=0 for {definition.ID}; use Rift instead.");
            if (definition.Rift != null)
                riftLevels.Add(0);
            riftLevels.Sort((a, b) => b.CompareTo(a));
            foreach (var z in riftLevels)
            {
                var bounds = z == 0 ? definition.Rift!.Value : definition.AdditionalRifts[z];
                var map = args.Map;
                if (z != 0)
                {
                    if (!definition.Levels.ContainsKey(z) ||
                        !_layers.TryOffsetLayer(new MapCoordinates(default, args.Map), z, out var layer))
                    {
                        Log.Warning($"Could not find authored rift level Z={z} for {definition.ID}.");
                        continue;
                    }
                    map = layer.MapId;
                }
                if (!_rift.TryOpen(map, bounds, definition.GridOrigin, definition.RiftCover, definition.RiftRailing))
                    Log.Warning($"Could not open authored rift at Z={z} for {definition.ID}. Check the level and aligned cover tiles.");
            }
            return;
        }
    }
}

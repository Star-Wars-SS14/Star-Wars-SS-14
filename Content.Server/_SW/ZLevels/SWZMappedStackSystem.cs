using System;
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
public sealed class SWZMappedStackSystem : EntitySystem
{
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly SWZStackSystem _stacks = default!;
    [Dependency] private readonly SWZExcavationSystem _excavation = default!;
    [Dependency] private readonly MapLayerSystem _layers = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SharedMapSystem _maps = default!;
    [Dependency] private readonly AtmosphereSystem _atmos = default!;

    [Dependency] private readonly SWZRiftSystem _rift = default!;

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
            if (definition.Rift != null && !_rift.TryOpen(definition, args.Map))
                Log.Warning($"Could not open authored rift for {definition.ID}. Check the aligned cover tiles.");
            return;
        }
    }
}

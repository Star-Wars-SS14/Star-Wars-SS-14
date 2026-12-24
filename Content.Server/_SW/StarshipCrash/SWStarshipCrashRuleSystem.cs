using System.Numerics;
using Content.Server.GameTicking.Rules;
using Content.Server.Maps;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Server.StationEvents;
using Content.Shared.GameTicking.Components;
using Content.Shared.GameTicking.Rules;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Station.Components;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._SW.StarshipCrash;

[RegisterComponent]
public sealed partial class SWStarshipCrashRuleComponent : Component
{
    [DataField] public float Chance = 0.225f;
    [DataField] public float EarliestSeconds = 1200f;
    [DataField] public float LatestSeconds = 2400f;
    [DataField] public int Attempts = 240;
    [DataField] public int Clearance = 4;
    [DataField] public EntProtoId Crash = "SWStarshipCrashInstantEffect";
    [DataField] public HashSet<string> GroundTiles = new()
    {
        "FloorPlanetDirt", "FloorDirt", "FloorPlanetGrass", "FloorGrass", "FloorAsteroidSand",
        "SWLegacyFloorPlanetDirt", "SWLegacyFloorAsteroidSand", "FloorAstroGrass", "SWLegacyFloorAstroGrass",
        "CMPlanetDirt", "CMPlanetDesert", "CMPlanetDesert1", "CMPlanetDesert2", "CMPlanetDesert3", "CMPlanetDesert4", "CMPlanetDesert5", "CMPlanetDesert6", "CMPlanetSand", "CMPlanetGrass", "CMPlanetGrass1", "CMPlanetGrass2", "CMPlanetGrass3", "CMPlanetGrassDirt", "CMPlanetGrassDirtNW", "CMPlanetGrassDirtNE", "CMPlanetGrassDirtSE", "CMPlanetGrassDirtSW", "CMPlanetGrassDirtNW2", "CMPlanetGrassDirtSE2", "CMPlanetGrassDirtNE2", "CMPlanetGrassDirtSW2", "CMPlanetGrassDirtNorth", "CMPlanetGrassDirtSouth", "CMPlanetGrassDirtWest", "CMPlanetGrassDirtEast", "CMPlanetMattedGrass", "CMPlanetStrata", "CMPlanetStrataMultiTiles", "RCMPlanetTallGrass", "RCMPlanetTallGrassCompositeNorth", "RCMPlanetTallGrassCompositeEast", "RCMPlanetTallGrassCompositeSouth", "RCMPlanetTallGrassCompositeWest", "RCMPlanetTallGrassCompositeNorthEast", "RCMPlanetTallGrassCompositeNorthWest", "RCMPlanetTallGrassCompositeSouthEast", "RCMPlanetTallGrassCompositeSouthWest", "FloorAsteroidSandUnvariantized",

    };
    public bool Chosen;
    public bool Done;
    public TimeSpan Due;
}

public sealed partial class SWStarshipCrashRuleSystem : GameRuleSystem<SWStarshipCrashRuleComponent>
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameMapManager _gameMap = default!;
    [Dependency] private EventManagerSystem _events = default!;
    [Dependency] private ServerStationSystem _stations = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedRoofSystem _roof = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;

    protected override void Started(Entity<SWStarshipCrashRuleComponent, GameRuleComponent> ent, ref GameRuleStartedEvent args)
    {
        base.Started(ent, ref args);
        ent.Comp1.Chosen = _random.NextFloat() < ent.Comp1.Chance;
        ent.Comp1.Done = false;
        ent.Comp1.Due = TimeSpan.FromSeconds(_random.NextFloat(ent.Comp1.EarliestSeconds, ent.Comp1.LatestSeconds));
    }

    protected override void ActiveTick(EntityUid uid, SWStarshipCrashRuleComponent rule, GameRuleComponent gameRule, float frameTime)
    {
        if (rule.Done || !rule.Chosen || GameTicker.RoundDuration() < rule.Due)
            return;
        rule.Done = true;
        if (!_events.EventsEnabled || _gameMap.GetSelectedMap()?.ID is not ("oldBalmora" or "newBalmora"))
            return;
        var stations = AllEntityQuery<StationEventEligibleComponent, StationDataComponent>();
        while (stations.MoveNext(out var station, out _, out var data))
        {
            var grid = _stations.GetLargestGrid(new Entity<StationDataComponent?>(station, data));
            if (grid is not { } target || !TryComp<MapGridComponent>(target, out var mapGrid))
                continue;
            var bounds = mapGrid.LocalAABB;
            if (bounds.Width < 2 * rule.Clearance + 1 || bounds.Height < 2 * rule.Clearance + 1)
                continue;
            for (var attempt = 0; attempt < rule.Attempts; attempt++)
            {
                var center = new Vector2i(_random.Next((int) bounds.Left + rule.Clearance, (int) bounds.Right - rule.Clearance),
                    _random.Next((int) bounds.Bottom + rule.Clearance, (int) bounds.Top - rule.Clearance));
                if (!IsSuitable(target, mapGrid, center, rule))
                    continue;
                var crash = Spawn(rule.Crash, _map.GridTileToLocal(target, mapGrid, center));
                if (TryComp<SWStarshipCrashServerComponent>(crash, out var state))
                    state.AutomaticGroundTiles = rule.GroundTiles;
                return;
            }
            return;
        }
    }

    private bool IsSuitable(EntityUid grid, MapGridComponent mapGrid, Vector2i center, SWStarshipCrashRuleComponent rule)
    {
        TryComp<RoofComponent>(grid, out var roof);
        for (var x = -rule.Clearance; x <= rule.Clearance; x++)
        for (var y = -rule.Clearance; y <= rule.Clearance; y++)
        {
            var tile = center + new Vector2i(x, y);
            var coords = _map.GridTileToLocal(grid, mapGrid, tile);
            if (!_map.TryGetTileRef(grid, mapGrid, coords, out var tileRef) || tileRef.Tile.IsEmpty ||
                _tiles[tileRef.Tile.TypeId] is not ContentTileDefinition def || !rule.GroundTiles.Contains(def.ID))
                return false;
            if (roof != null && _roof.IsRooved(new Entity<MapGridComponent, RoofComponent>(grid, mapGrid, roof), tile))
                return false;
            foreach (var anchored in _map.GetAnchoredEntities(grid, mapGrid, tile))
            {
                if (TryComp<PhysicsComponent>(anchored, out var body) && body.Hard)
                    return false;
            }
        }
        return true;
    }
}

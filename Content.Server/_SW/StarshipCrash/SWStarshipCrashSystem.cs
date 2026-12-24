using System.Numerics;
using System.Linq;
using Content.Shared.Maps;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Robust.Shared.Physics.Components;
using Content.Server.Chat.Systems;
using Content.Server.Explosion.EntitySystems;
using Content.Server.Maps;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Shared.Station.Components;
using Content.Shared._SW.StarshipCrash;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Server.GameStates;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._SW.StarshipCrash;

[RegisterComponent]
public sealed partial class SWStarshipCrashServerComponent : Component
{
    [DataField] public string Explosion = "SWStarshipCrashExplosion";
    [DataField] public float Intensity = 750f;
    [DataField] public float MaxIntensity = 100f;
    [DataField] public SoundSpecifier DescentSound = new SoundPathSpecifier("/Audio/_SW/Effects/StarshipCrash/descent.ogg");
    [DataField] public SoundSpecifier DebrisSound = new SoundPathSpecifier("/Audio/_SW/Effects/StarshipCrash/debris.ogg");
    [DataField] public SoundSpecifier FlightSound = new SoundPathSpecifier("/Audio/Effects/Shuttle/shuttle_impact3.ogg");
    [DataField] public List<EntProtoId> FreighterLoot = new() { "ScrapSteel", "ScrapAirlock1", "CrateMedicalSupplies", "SWCrateMRE" };
    [DataField] public List<EntProtoId> RepublicLoot = new() { "ScrapSteel", "ScrapAirlock1", "SWStarshipCrashRepublicCrate", "CrateMedicalSupplies", "SWStarshipCrashRepublicRecorder" };
    [DataField] public List<EntProtoId> EmpireLoot = new() { "ScrapSteel", "ScrapAirlock1", "SWStarshipCrashEmpireCrate", "CrateMedicalSupplies", "SWStarshipCrashEmpireRecorder" };
    public EntityUid Grid;
    public MapId Map;
    public Vector2 Center;
    public HashSet<string>? AutomaticGroundTiles;
    public bool DescentPlayed;
    public bool FlightPlayed;
    public bool DebrisPlayed;
    public bool Impacted;
    public bool LootSpawned;
    public bool GlobalPvsRemoved;
    public MapCoordinates ImpactPosition;
    public TimeSpan NextExplosionCheck;
    public Dictionary<EntityCoordinates, EntityUid> WreckPositions = new();
}

public sealed partial class SWStarshipCrashSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ExplosionSystem _explosions = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private PvsOverrideSystem _pvs = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IGameMapManager _gameMap = default!;
    [Dependency] private ServerStationSystem _stations = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedRoofSystem _roof = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWStarshipCrashComponent, MapInitEvent>(OnMapInit);
    }

    private Vector2 GridPosition(TransformComponent xform, EntityUid grid) => xform.ParentUid == grid
        ? xform.LocalPosition
        : _transform.ToCoordinates(grid, _transform.ToMapCoordinates(xform.Coordinates)).Position;

    private void OnMapInit(Entity<SWStarshipCrashComponent> ent, ref MapInitEvent args)
    {
        var xform = Transform(ent);
        if (ent.Comp.Active || !TryComp<SWStarshipCrashServerComponent>(ent, out var state) ||
            xform.GridUid is not { } grid || xform.MapID == MapId.Nullspace || !HasComp<MapGridComponent>(grid))
        {
            QueueDel(ent);
            return;
        }
        state.Grid = grid;
        state.Map = xform.MapID;
        state.Center = GridPosition(xform, grid);

        ent.Comp.StartedAt = _timing.CurTime;
        ent.Comp.Heading = _random.NextFloat(0f, MathF.PI * 2f);
        ent.Comp.Seed = _random.Next(0, int.MaxValue);
        ent.Comp.Variant = (SWCrashVariant) (_random.Next(4) switch { 0 or 1 => 0, 2 => 1, _ => 2 });
        ent.Comp.Active = true;
        Dirty(ent);
        _pvs.AddGlobalOverride(ent.Owner);

        var filter = Filter.Empty().AddWhereAttachedEntity(uid => Transform(uid).MapID == state.Map);
        var station = _stations.GetOwningStation(ent);
        var balmora = _gameMap.GetSelectedMap()?.ID is "oldBalmora" or "newBalmora" &&
                      station is { } owner && HasComp<StationEventEligibleComponent>(owner);
        var key = balmora ? ent.Comp.Variant switch
        {
            SWCrashVariant.Republic => "sw-starship-crash-warning-republic",
            SWCrashVariant.Empire => "sw-starship-crash-warning-empire",
            _ => "sw-starship-crash-warning-freighter",
        } : "sw-starship-crash-warning-neutral";
        _chat.DispatchFilteredAnnouncement(filter,
            Loc.GetString(key, ("x", (int) state.Center.X), ("y", (int) state.Center.Y), ("seconds", (int) ent.Comp.ImpactDelay)),
            ent, Loc.GetString(balmora ? "sw-starship-crash-sender-balmora" : "sw-starship-crash-sender"), playSound: false);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<SWStarshipCrashComponent, SWStarshipCrashServerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var crash, out var state, out var xform))
        {
            if (!crash.Active || xform.GridUid != state.Grid || xform.MapID != state.Map ||
                !HasComp<MapGridComponent>(state.Grid) || Vector2.DistanceSquared(GridPosition(xform, state.Grid), state.Center) > 0.0001f)
            {
                QueueDel(uid);
                continue;
            }
            if (MetaData(uid).EntityPaused)
                continue;
            var elapsed = (float) (_timing.CurTime - crash.StartedAt).TotalSeconds;
            if (!state.DescentPlayed && elapsed >= crash.ImpactDelay - 5.5f)
            {
                state.DescentPlayed = true;
                var pos = _transform.ToMapCoordinates(xform.Coordinates);
                _audio.PlayStatic(state.DescentSound, Filter.Pvs(pos).AddInRange(pos, 48f), xform.Coordinates, true,
                    state.DescentSound.Params.WithMaxDistance(48f).WithReferenceDistance(8f).WithRolloffFactor(0.35f));
            }
            if (!state.FlightPlayed && elapsed >= crash.ImpactDelay - 3f)
            {
                state.FlightPlayed = true;
                var pos = _transform.ToMapCoordinates(xform.Coordinates);
                _audio.PlayStatic(state.FlightSound, Filter.Pvs(pos).AddInRange(pos, 48f), xform.Coordinates, true,
                    state.FlightSound.Params.WithMaxDistance(48f));
            }
            if (!state.Impacted && elapsed >= crash.ImpactDelay)
            {
                state.Impacted = true;
                state.ImpactPosition = _transform.ToMapCoordinates(xform.Coordinates);
                _explosions.QueueExplosion(state.ImpactPosition, state.Explosion,
                    state.Intensity, 5f, state.MaxIntensity, uid, maxTileBreak: 1, canCreateVacuum: false);
                SpawnCrashWreckage(crash, state);
            }
            if (state.Impacted && !state.DebrisPlayed && elapsed >= crash.ImpactDelay + 0.7f)
            {
                state.DebrisPlayed = true;
                var pos = _transform.ToMapCoordinates(xform.Coordinates);
                _audio.PlayStatic(state.DebrisSound, Filter.Pvs(pos).AddInRange(pos, 40f), xform.Coordinates, true,
                    state.DebrisSound.Params.WithMaxDistance(40f).WithReferenceDistance(6f).WithRolloffFactor(0.5f));
            }
            if (state.Impacted && !state.LootSpawned && _timing.CurTime >= state.NextExplosionCheck)
            {
                state.NextExplosionCheck = _timing.CurTime + TimeSpan.FromSeconds(elapsed >= crash.ImpactDelay + 8f ? 1 : 0.2);
                if (!_explosions.IsSWCrashExplosionPending(uid, state.Explosion, state.ImpactPosition))
                {
                    state.LootSpawned = true;
                    SpawnCrashLoot(crash, state);
                }
                else if (elapsed >= crash.ImpactDelay + 8f && !state.GlobalPvsRemoved)
                {
                    state.GlobalPvsRemoved = true;
                    _pvs.RemoveGlobalOverride(uid);
                }
            }
            if (state.LootSpawned && elapsed >= crash.ImpactDelay + 8f)
                QueueDel(uid);
        }
    }

    private void SpawnCrashWreckage(SWStarshipCrashComponent crash, SWStarshipCrashServerComponent state)
    {
        var positions = FindLootPositions(state.Grid, state.Center, crash.Heading, state.AutomaticGroundTiles);
        // Reserve the first two positions for surviving crates.
        var near = positions.Skip(2).OrderBy(p => Vector2.DistanceSquared(p.Position, state.Center)).ToList();
        if (near.Count > 0)
        {
            var engine = Spawn("SWStarshipCrashEngine", near[0]);
            state.WreckPositions.Add(near[0], engine);
            near.RemoveAt(0);
        }
        // Each section uses a different clear tile; spread along and across the flight path.
        var forward = new Vector2(MathF.Cos(crash.Heading), MathF.Sin(crash.Heading));
        var side = new Vector2(-forward.Y, forward.X);
        var sections = new (string Prototype, Vector2 Offset)[]
        {
            ("SWStarshipCrashHull", -forward * 2f),
            ("SWStarshipCrashWing", side * 3f),
            ("SWStarshipCrashCockpit", forward * 3f - side * 2f),
        };
        foreach (var (prototype, offset) in sections)
        {
            if (near.Count == 0)
                break;
            var target = state.Center + offset;
            var position = near.MinBy(p => Vector2.DistanceSquared(p.Position, target));
            var wreck = Spawn(prototype, position);
            state.WreckPositions.Add(position, wreck);
            near.Remove(position);
        }
    }

    private void SpawnCrashLoot(SWStarshipCrashComponent crash, SWStarshipCrashServerComponent state)
    {
        var loot = crash.Variant switch
        {
            SWCrashVariant.Republic => state.RepublicLoot,
            SWCrashVariant.Empire => state.EmpireLoot,
            _ => state.FreighterLoot,
        };
        var positions = FindLootPositions(state.Grid, state.Center, crash.Heading, state.AutomaticGroundTiles)
            .Where(p => !state.WreckPositions.ContainsKey(p)).ToList();
        var fallback = new EntityCoordinates(state.Grid, state.Center);
        // If all clear cells disappeared, reserve the fallback for the primary crate.
        if (positions.Count == 0 && state.WreckPositions.TryGetValue(fallback, out var blockingWreck))
        {
            QueueDel(blockingWreck);
            state.WreckPositions.Remove(fallback);
        }
        var cargo = loot.Where(p => p.Id is not ("ScrapSteel" or "ScrapAirlock1") &&
                                    !p.Id.EndsWith("Recorder", StringComparison.Ordinal)).ToList();
        var used = new HashSet<EntityCoordinates>();
        for (var i = 0; i < cargo.Count; i++)
        {
            // Preserve the primary cargo if nothing is clear; optional crates need distinct tiles.
            if (i >= positions.Count && i > 0)
                break;
            var destination = i < positions.Count ? positions[i] : fallback;
            used.Add(destination);
            Spawn(cargo[i], destination);
        }
        var near = positions.Where(p => !used.Contains(p) && !state.WreckPositions.ContainsKey(p))
            .OrderBy(p => Vector2.DistanceSquared(p.Position, state.Center)).ToList();
        foreach (var proto in loot)
        {
            if (proto.Id is "ScrapSteel" or "ScrapAirlock1")
            {
                if (near.Count == 0)
                    continue;
                Spawn(proto, near[0]);
                near.RemoveAt(0);
            }
            else if (proto.Id.EndsWith("Recorder", StringComparison.Ordinal))
            {
                // The recorder is small and must survive even on a completely blocked site.
                Spawn(proto, near.Count > 0 ? near[0] : fallback);
            }
        }
    }

    // Bounded flood fill keeps the thrown cargo on dry, uncovered and connected floor.
    private List<EntityCoordinates> FindLootPositions(EntityUid grid, Vector2 center, float heading, HashSet<string>? automaticGroundTiles)
    {
        var result = new List<EntityCoordinates>();
        if (!TryComp<MapGridComponent>(grid, out var mapGrid))
            return result;
        TryComp<RoofComponent>(grid, out var roof);
        var origin = new Vector2i((int) MathF.Floor(center.X), (int) MathF.Floor(center.Y));
        var visited = new HashSet<Vector2i>();
        var queue = new Queue<Vector2i>();
        var points = new List<Vector2i>();
        var directions = new[] { new Vector2i(1, 0), new Vector2i(-1, 0), new Vector2i(0, 1), new Vector2i(0, -1) };
        var allowRoof = false;
        bool IsClear(Vector2i tile)
        {
            var coords = _map.GridTileToLocal(grid, mapGrid, tile);
            if (!_map.TryGetTileRef(grid, mapGrid, coords, out var tileRef) || tileRef.Tile.IsEmpty ||
                _tiles[tileRef.Tile.TypeId] is not ContentTileDefinition def ||
                (automaticGroundTiles != null && !automaticGroundTiles.Contains(def.ID)) ||
                def.ID.Contains("water", StringComparison.OrdinalIgnoreCase) ||
                def.ID.Contains("lava", StringComparison.OrdinalIgnoreCase))
                return false;
            if (!allowRoof && roof != null && _roof.IsRooved(new Entity<MapGridComponent, RoofComponent>(grid, mapGrid, roof), tile))
                return false;
            foreach (var anchored in _map.GetAnchoredEntities(grid, mapGrid, tile))
                if (TryComp<PhysicsComponent>(anchored, out var body) && body.Hard)
                    return false;
            return true;
        }
        // If the impact itself is obstructed, choose the nearest open tile as the search root.
        for (var pass = 0; pass < 2 && queue.Count == 0; pass++)
        {
            // Manual strikes inside a building still need accessible loot.
            allowRoof = pass == 1;
            for (var radius = 0; radius <= 8 && queue.Count == 0; radius++)
            for (var x = -radius; x <= radius && queue.Count == 0; x++)
            for (var y = -radius; y <= radius && queue.Count == 0; y++)
            {
                var candidate = origin + new Vector2i(x, y);
                if (!IsClear(candidate))
                    continue;
                visited.Add(candidate);
                queue.Enqueue(candidate);
            }
        }
        while (queue.TryDequeue(out var current))
        {
            points.Add(current);
            foreach (var direction in directions)
            {
                var next = current + direction;
                if (Math.Abs(next.X - origin.X) > 8 || Math.Abs(next.Y - origin.Y) > 8 ||
                    !visited.Add(next) || !IsClear(next))
                    continue;
                queue.Enqueue(next);
            }
        }
        // If a roof alone leaves only one clear tile, try its immediate neighbours.
        if (points.Count == 1 && !allowRoof)
        {
            allowRoof = true;
            foreach (var direction in directions)
            {
                var candidate = points[0] + direction;
                if (Math.Abs(candidate.X - origin.X) <= 8 && Math.Abs(candidate.Y - origin.Y) <= 8 && IsClear(candidate))
                    points.Add(candidate);
            }
        }
        var forward = new Vector2(MathF.Cos(heading), MathF.Sin(heading));
        var ordered = points.Select(p => (Tile: p, Offset: new Vector2(p.X - origin.X, p.Y - origin.Y)))
            .Where(p => p.Offset.Length() is >= 6f and <= 8f && Vector2.Dot(p.Offset, forward) > 0f)
            .OrderByDescending(p => Vector2.Dot(p.Offset, forward) - MathF.Abs(p.Offset.Length() - 7f));
        var selected = new HashSet<Vector2i>();
        foreach (var point in ordered)
        {
            selected.Add(point.Tile);
            result.Add(_map.GridTileToLocal(grid, mapGrid, point.Tile));
        }
        foreach (var point in points.OrderByDescending(p => (p.X - origin.X) * (p.X - origin.X) + (p.Y - origin.Y) * (p.Y - origin.Y)))
        {
            if (selected.Add(point))
                result.Add(_map.GridTileToLocal(grid, mapGrid, point));
        }
        return result;
    }
}

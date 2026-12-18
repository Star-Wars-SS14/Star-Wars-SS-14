using System.Numerics;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._SW.Artillery;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Server.GameStates;
using Robust.Server.Player;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._SW.Artillery;

public sealed partial class SWOrbitalStrikeSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private MapSystem _maps = default!;
    [Dependency] private ExplosionSystem _explosions = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private PvsOverrideSystem _pvs = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWOrbitalStrikeComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<SWOrbitalStrikeComponent> ent, ref MapInitEvent args)
    {
        var xform = Transform(ent);
        if (ent.Comp.Active ||
            xform.GridUid is not { } grid || xform.MapID == MapId.Nullspace ||
            !TryComp<MapGridComponent>(grid, out var mapGrid))
        {
            QueueDel(ent);
            return;
        }

        var state = EnsureComp<SWOrbitalStrikeRuntimeComponent>(ent);
        state.Grid = grid;
        state.Map = xform.MapID;
        state.Center = GridPosition(xform, grid);
        SelectImpacts(ent.Comp, grid, mapGrid, state.Center);
        ent.Comp.Fired = 0;
        ent.Comp.StartedAt = _timing.CurTime;
        ent.Comp.Active = true;
        Dirty(ent);
        if (!ent.Comp.Precision)
            _pvs.AddGlobalOverride(ent.Owner);
        var soundRange = ent.Comp.Precision ? 24f : 40f;
        var mapPosition = _transform.ToMapCoordinates(xform.Coordinates);
        var filter = Filter.Pvs(mapPosition).AddInRange(mapPosition, soundRange);
        _audio.PlayStatic(ent.Comp.Sound, filter, xform.Coordinates, true,
            ent.Comp.Sound.Params.WithMaxDistance(soundRange));
    }

    private void SelectImpacts(SWOrbitalStrikeComponent strike, EntityUid grid, MapGridComponent mapGrid, Vector2 center)
    {
        var impacts = new List<Vector2>(37);
        var times = new List<float>(37);
        if (!strike.Precision)
        {
            float[] delays = { 0f, 0.13f, 0.29f, 0.50f, 0.67f, 0.86f };
            for (var slot = 0; slot < 36; slot++)
            {
                for (var attempt = 0; attempt < 32; attempt++)
                {
                    var offset = new Vector2(_random.Next(-22, 23), _random.Next(-15, 16));
                    if (offset.LengthSquared() < 8f ||
                        impacts.Exists(existing => Vector2.DistanceSquared(existing, offset) < 8f))
                        continue;

                    var coords = new EntityCoordinates(grid, center + offset);
                    if (!_maps.TryGetTileRef(grid, mapGrid, coords, out var tile) || tile.Tile.IsEmpty)
                        continue;

                    impacts.Add(offset);
                    var withinGroup = slot % 6;
                    var jitter = withinGroup == 0 ? 0f : _random.NextFloat(-0.03f, 0.03f);
                    times.Add(5.2f + 1.6f * (slot / 6) + delays[withinGroup] + jitter);
                    break;
                }
            }
        }

        impacts.Add(Vector2.Zero);
        times.Add(strike.Precision ? 5.2f : 15.2f);
        strike.Impacts = impacts.ToArray();
        strike.ImpactTimes = times.ToArray();
    }
    private Vector2 GridPosition(TransformComponent xform, EntityUid grid)
    {
        if (xform.ParentUid == grid)
            return xform.LocalPosition;

        return _transform.ToCoordinates(grid, _transform.ToMapCoordinates(xform.Coordinates)).Position;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<SWOrbitalStrikeComponent, SWOrbitalStrikeRuntimeComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var strike, out var state, out var xform))
        {
            if (!strike.Active || !strike.HasValidSchedule || xform.GridUid != state.Grid || xform.MapID != state.Map ||
                !TryComp<MapGridComponent>(state.Grid, out var grid))
            {
                QueueDel(uid);
                continue;
            }

            if (Vector2.DistanceSquared(GridPosition(xform, state.Grid), state.Center) > 0.0001f)
            {
                QueueDel(uid);
                continue;
            }
            if (MetaData(uid).EntityPaused)
                continue;

            var elapsed = (float) (_timing.CurTime - strike.StartedAt).TotalSeconds;
            while (state.Next < strike.Impacts.Length && elapsed >= strike.ImpactAt(state.Next))
            {
                var index = state.Next++;
                var coords = new EntityCoordinates(state.Grid, state.Center + strike.Impacts[index]);
                if (!_maps.TryGetTileRef(state.Grid, grid, coords, out var tile) || tile.Tile.IsEmpty)
                    continue;

                var final = index == strike.Impacts.Length - 1;
                _explosions.QueueExplosion(_transform.ToMapCoordinates(coords), "SWOrbitalHighExplosive",
                    final ? strike.FinalIntensity : strike.SideIntensity, 5f,
                    final ? strike.FinalMaxIntensity : strike.SideMaxIntensity, uid,
                    maxTileBreak: 1, canCreateVacuum: false);
                strike.Fired |= 1UL << index;
                Dirty(uid, strike);
            }

            if (elapsed >= strike.ImpactAt(strike.Impacts.Length - 1) + 3.1f)
                QueueDel(uid);
        }
    }
}

[RegisterComponent]
public sealed partial class SWOrbitalStrikeRuntimeComponent : Component
{
    public EntityUid Grid;
    public MapId Map;
    public Vector2 Center;
    public int Next;
}

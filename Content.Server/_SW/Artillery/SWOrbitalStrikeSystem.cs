using System.Numerics;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._SW.Artillery;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Server.GameStates;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;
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
        _audio.PlayPvs(ent.Comp.Sound, ent.Owner, AudioParams.Default.WithMaxDistance(24f));
    }

    private void SelectImpacts(SWOrbitalStrikeComponent strike, EntityUid grid, MapGridComponent mapGrid, Vector2 center)
    {
        var impacts = new List<Vector2>(17);
        var times = new List<float>(17);
        if (!strike.Precision)
        {
            var startAngle = _random.NextFloat(0f, MathF.Tau);
            var direction = _random.Next(2) == 0 ? -1f : 1f;
            var nearIndex = 0;
            var farIndex = 0;
            for (var slot = 0; slot < 16; slot++)
            {
                // Alternate until the six near sectors are exhausted.
                var near = slot < 12 && slot % 2 == 0;
                var sector = near ? nearIndex++ : farIndex++;
                var count = near ? 6 : 10;
                var minRadius = near ? 4f : 9f;
                var maxRadius = near ? 6f : 12f;
                for (var attempt = 0; attempt < 16; attempt++)
                {
                    // Fall back to the sector axis if random candidates fail.
                    var fallback = attempt == 15;
                    var angle = startAngle + direction * sector * MathF.Tau / count +
                                (fallback ? 0f : _random.NextFloat(-0.1f, 0.1f));
                    var radius = fallback ? (near ? 5.25f : 10.5f) : _random.NextFloat(minRadius, maxRadius);
                    var offset = new Vector2(MathF.Round(MathF.Cos(angle) * radius), MathF.Round(MathF.Sin(angle) * radius));
                    var lengthSquared = offset.LengthSquared();
                    if (lengthSquared < minRadius * minRadius || lengthSquared > maxRadius * maxRadius ||
                        impacts.Exists(existing => Vector2.DistanceSquared(existing, offset) < 9f))
                        continue;

                    var coords = new EntityCoordinates(grid, center + offset);
                    if (!_maps.TryGetTileRef(grid, mapGrid, coords, out var tile) || tile.Tile.IsEmpty)
                        continue;

                    impacts.Add(offset);
                    times.Add(5.2f + slot * 0.4f);
                    break;
                }
            }
        }

        impacts.Add(Vector2.Zero);
        times.Add(strike.Precision ? 5.2f : 12.2f);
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
                strike.Fired |= 1u << index;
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

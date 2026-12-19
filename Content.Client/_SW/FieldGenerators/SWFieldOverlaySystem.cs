using System.Numerics;
using Content.Shared._SW.FieldGenerators;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client._SW.FieldGenerators;

public sealed class SWFieldOverlaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IGameTiming _timing = default!;
    private SWFieldOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new SWFieldOverlay(EntityManager, _timing);
        _overlays.AddOverlay(_overlay);
        SubscribeNetworkEvent<SWFieldImpactEvent>(OnImpact);
    }

    private void OnImpact(SWFieldImpactEvent ev)
    {
        var uid = GetEntity(ev.Generator);
        if (Exists(uid))
            _overlay.Impact(uid, ev.LocalPosition, ev.Heavy);
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay(_overlay);
        base.Shutdown();
    }
}

public sealed class SWFieldOverlay : Overlay
{
    private readonly IEntityManager _entities;
    private readonly IGameTiming _timing;
    private readonly SharedTransformSystem _transform;
    private readonly Dictionary<EntityUid, State> _states = new();
    private readonly Vector2[] _vertices = new Vector2[192];
    private readonly Vector2[] _cell = new Vector2[6];

    private sealed class State
    {
        public bool Active;
        public TimeSpan Changed;
        public readonly List<(Vector2 Position, TimeSpan Time, bool Heavy)> Impacts = new();
    }

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public SWFieldOverlay(IEntityManager entities, IGameTiming timing)
    {
        _entities = entities;
        _timing = timing;
        _transform = entities.System<SharedTransformSystem>();
    }

    private TimeSpan EntityTime(EntityUid uid) =>
        _timing.CurTime - _entities.System<MetaDataSystem>().GetPauseTime(uid);

    public void Impact(EntityUid uid, Vector2 position, bool heavy)
    {
        var now = EntityTime(uid);
        if (!_states.TryGetValue(uid, out var state))
        {
            var active = _entities.TryGetComponent<SWFieldGeneratorComponent>(uid, out var field) && field.Active;
            _states[uid] = state = new State { Active = active, Changed = now - TimeSpan.FromSeconds(5) };
        }
        state.Impacts.Add((position, now, heavy));
        if (state.Impacts.Count > 8)
            state.Impacts.RemoveAt(0);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var query = _entities.EntityQueryEnumerator<SWFieldGeneratorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var field, out var xform))
        {
            if (xform.MapID != args.MapId)
                continue;
            var now = EntityTime(uid);
            if (!_states.TryGetValue(uid, out var state))
                _states[uid] = state = new State { Active = field.Active, Changed = now - TimeSpan.FromSeconds(5) };
            if (state.Active != field.Active)
            {
                state.Active = field.Active;
                state.Changed = now;
            }
            var age = (float) (now - state.Changed).TotalSeconds;
            if (!field.Active && age > 1.2f)
                continue;
            var alpha = field.Active ? Math.Clamp(age / 1.2f, 0, 1) : Math.Clamp(1 - age / 1.2f, 0, 1);
            var center = _transform.GetWorldPosition(xform);
            var rotation = _transform.GetWorldRotation(xform);
            var color = Color.FromHex(field.Particle ? "#ffb341" : "#43cfff");
            state.Impacts.RemoveAll(i => (now - i.Time).TotalSeconds > 1.4);
            DrawTransition(args.WorldHandle, center, color, age);
            DrawImpacts(args.WorldHandle, center, rotation, color, state, now);
            DrawBoundary(args, center, rotation, color, field, state, now, alpha);
        }
        var removed = new List<EntityUid>();
        foreach (var (uid, _) in _states)
        {
            if (!_entities.EntityExists(uid))
                removed.Add(uid);
        }
        foreach (var uid in removed)
            _states.Remove(uid);
    }

    private void DrawTransition(DrawingHandleWorld handle, Vector2 center, Color color, float age)
    {
        if (age < 0 || age > 1.2f)
            return;
        var strength = 1 - age / 1.2f;
        var radius = 0.8f + age * 4;
        handle.DrawCircle(center, 0.8f + strength * 0.8f, color.WithAlpha(strength * 0.12f));
        for (var i = 0; i < 48; i++)
        {
            var a = i * MathF.Tau / 48;
            var b = (i + 1) * MathF.Tau / 48;
            _vertices[i * 2] = center + new Vector2(MathF.Cos(a), MathF.Sin(a)) * radius;
            _vertices[i * 2 + 1] = center + new Vector2(MathF.Cos(b), MathF.Sin(b)) * radius;
        }
        handle.DrawPrimitives(DrawPrimitiveTopology.LineList, _vertices.AsSpan(0, 96), color.WithAlpha(strength * 0.65f));
    }

    private void DrawImpacts(DrawingHandleWorld handle, Vector2 center, Angle rotation, Color color, State state, TimeSpan now)
    {
        foreach (var impact in state.Impacts)
        {
            var elapsed = (float) (now - impact.Time).TotalSeconds;
            var flash = Math.Clamp(1 - elapsed / (impact.Heavy ? 0.55f : 0.3f), 0, 1);
            if (flash <= 0)
                continue;
            var hit = center + rotation.RotateVec(impact.Position);
            var size = impact.Heavy ? 0.9f : 0.4f;
            handle.DrawCircle(hit, size, color.WithAlpha(flash * 0.16f));
            handle.DrawCircle(hit, size * 0.32f, Color.White.WithAlpha(flash * 0.8f));
            for (var i = 0; i < 6; i++)
            {
                var a = i * MathF.Tau / 6 + elapsed * 2;
                var direction = new Vector2(MathF.Cos(a), MathF.Sin(a));
                _vertices[i * 2] = hit + direction * size * 0.2f;
                _vertices[i * 2 + 1] = hit + direction * size * (impact.Heavy ? 1.5f : 1f);
            }
            handle.DrawPrimitives(DrawPrimitiveTopology.LineList, _vertices.AsSpan(0, 12), color.WithAlpha(flash * 0.8f));
        }
    }

    private void DrawBoundary(in OverlayDrawArgs args, Vector2 center, Angle rotation, Color color,
        SWFieldGeneratorComponent field, State state, TimeSpan now, float alpha)
    {
        var radius = Math.Clamp(field.Radius, 5, 50);
        var count = (int) MathF.Ceiling(MathF.Tau * radius / 0.75f);
        var bounds = args.WorldBounds.Enlarged(2);
        for (var k = 0; k < count; k++)
        {
            var angle = k * MathF.Tau / count;
            var nextAngle = (k + 1) * MathF.Tau / count;
            var radial = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var tangent = new Vector2(-radial.Y, radial.X);
            var point = center + radial * radius;
            if (!bounds.Contains(point))
                continue;
            var next = center + new Vector2(MathF.Cos(nextAngle), MathF.Sin(nextAngle)) * radius;
            DrawBand(args.WorldHandle, point, next, radial, color, alpha);
            var pulse = Pulse(point, center, rotation, state, now);
            var width = MathF.Tau * radius / count * 0.51f;
            var flicker = 0.75f + 0.25f * MathF.Sin((float) now.TotalSeconds * 2.4f + angle * 9);
            DrawCell(args.WorldHandle, point, radial, tangent, width, field.Particle, color, alpha, pulse, flicker);
            DrawCell(args.WorldHandle, point + radial * 0.35f + tangent * width, radial, tangent, width,
                field.Particle, color, alpha * 0.65f, pulse, flicker);
            DrawCell(args.WorldHandle, point - radial * 0.35f + tangent * width, radial, tangent, width,
                field.Particle, color, alpha * 0.65f, pulse, flicker);
        }
    }

    private void DrawBand(DrawingHandleWorld handle, Vector2 a, Vector2 b, Vector2 radial, Color color, float alpha)
    {
        _vertices[0] = a - radial * 0.55f;
        _vertices[1] = a + radial * 0.55f;
        _vertices[2] = b + radial * 0.55f;
        _vertices[3] = _vertices[0];
        _vertices[4] = _vertices[2];
        _vertices[5] = b - radial * 0.55f;
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _vertices.AsSpan(0, 6), color.WithAlpha(alpha * 0.045f));
        _vertices[0] = a;
        _vertices[1] = b;
        handle.DrawPrimitives(DrawPrimitiveTopology.LineList, _vertices.AsSpan(0, 2), color.WithAlpha(alpha * 0.55f));
    }

    private static float Pulse(Vector2 point, Vector2 center, Angle rotation, State state, TimeSpan now)
    {
        var pulse = 0f;
        foreach (var impact in state.Impacts)
        {
            var age = (float) (now - impact.Time).TotalSeconds;
            var hit = center + rotation.RotateVec(impact.Position);
            var wave = MathF.Abs(Vector2.Distance(hit, point) - age * 14f);
            pulse = Math.Max(pulse, Math.Clamp(1 - wave / (impact.Heavy ? 2f : 1.4f), 0, 1) * Math.Clamp(1 - age / 1.4f, 0, 1));
        }
        return pulse;
    }

    private void DrawCell(DrawingHandleWorld handle, Vector2 p, Vector2 radial, Vector2 tangent, float width,
        bool particle, Color color, float alpha, float pulse, float flicker)
    {
        var depth = particle ? 0.22f : 0.34f;
        _cell[0] = p - tangent * width;
        _cell[1] = p - tangent * (particle ? 0 : width * 0.5f) + radial * depth;
        _cell[2] = p + tangent * (particle ? 0 : width * 0.5f) + radial * depth;
        _cell[3] = p + tangent * width;
        _cell[4] = p + tangent * (particle ? 0 : width * 0.5f) - radial * depth;
        _cell[5] = p - tangent * (particle ? 0 : width * 0.5f) - radial * depth;
        if (pulse > 0.08f)
        {
            for (var i = 0; i < 6; i++)
            {
                _vertices[i * 3] = p;
                _vertices[i * 3 + 1] = _cell[i];
                _vertices[i * 3 + 2] = _cell[(i + 1) % 6];
            }
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _vertices.AsSpan(0, 18), color.WithAlpha(alpha * pulse * 0.22f));
        }
        for (var i = 0; i < 6; i++)
        {
            _vertices[i * 2] = _cell[i];
            _vertices[i * 2 + 1] = _cell[(i + 1) % 6];
        }
        handle.DrawPrimitives(DrawPrimitiveTopology.LineList, _vertices.AsSpan(0, 12), color.WithAlpha(alpha * (0.25f * flicker + 0.65f * pulse)));
    }
}

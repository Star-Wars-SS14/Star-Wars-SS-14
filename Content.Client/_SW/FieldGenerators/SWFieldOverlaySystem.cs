using System.Numerics;
using System.Runtime.InteropServices;
using Content.Shared._SW.FieldGenerators;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client._SW.FieldGenerators;

public sealed partial class SWFieldOverlaySystem : EntitySystem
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
    private readonly Vector2[] _cellBuffer = new Vector2[6];
    private readonly SWFieldImpact[] _impactBuffer = new SWFieldImpact[8];
    private readonly List<DrawVertexUV2DColor> _band = new(4096);
    private readonly List<DrawVertexUV2DColor> _fills = new(2048);
    private readonly List<DrawVertexUV2DColor> _lines = new(4096);
    private readonly List<EntityUid> _removed = new();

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
            DrawBoundary(args, center, rotation, field, state, now, alpha);
        }
        _removed.Clear();
        foreach (var (uid, _) in _states)
        {
            if (!_entities.EntityExists(uid))
                _removed.Add(uid);
        }
        foreach (var uid in _removed)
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

    private void DrawBoundary(in OverlayDrawArgs args, Vector2 center, Angle rotation,
        SWFieldGeneratorComponent field, State state, TimeSpan now, float alpha)
    {
        // The glow and outer cell rows fit inside this margin. Skip geometry only when
        // the complete expanded viewport is outside or strictly inside the circle.
        var bounds = args.WorldBounds.CalcBoundingBox().Enlarged(2.5f);
        var radius = Math.Clamp(field.RadiusAt(now), 5f, 50f);
        var nearX = Math.Max(0f, Math.Max(bounds.Left - center.X, center.X - bounds.Right));
        var nearY = Math.Max(0f, Math.Max(bounds.Bottom - center.Y, center.Y - bounds.Top));
        var farX = Math.Max(MathF.Abs(bounds.Left - center.X), MathF.Abs(bounds.Right - center.X));
        var farY = Math.Max(MathF.Abs(bounds.Bottom - center.Y), MathF.Abs(bounds.Top - center.Y));
        var radiusSquared = radius * radius;
        if (nearX * nearX + nearY * nearY > radiusSquared ||
            farX * farX + farY * farY < radiusSquared)
            return;

        _band.Clear();
        _fills.Clear();
        _lines.Clear();
        var impacts = _impactBuffer.AsSpan();
        var count = Math.Min(state.Impacts.Count, impacts.Length);
        for (var i = 0; i < count; i++)
        {
            var hit = state.Impacts[i];
            impacts[i] = new SWFieldImpact(hit.Position, (float) (now - hit.Time).TotalSeconds, hit.Heavy);
        }

        var detailFade = Math.Clamp((140f - args.WorldBounds.Box.Width) / 60f, 0f, 1f);
        SWFieldGeometry.Build(center, rotation, radius, field.Particle,
            (float) now.TotalSeconds, alpha, impacts[..count], bounds,
            _band, _fills, _lines, detailFade, _cellBuffer);
        var handle = args.WorldHandle;
        if (_band.Count != 0)
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, Texture.White, CollectionsMarshal.AsSpan(_band));
        if (_fills.Count != 0)
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, Texture.White, CollectionsMarshal.AsSpan(_fills));
        if (_lines.Count != 0)
            handle.DrawPrimitives(DrawPrimitiveTopology.LineList, Texture.White, CollectionsMarshal.AsSpan(_lines));
    }
}

/// <summary>One impact in generator-local axes and its elapsed time.</summary>
internal readonly record struct SWFieldImpact(Vector2 Position, float Age, bool Heavy);

/// <summary>
/// Produces the actual batched geometry for both the overlay and offline inspection.
/// Cells are tiled in unwrapped polar coordinates with an even number of columns,
/// then projected back onto the ring so the seam has the same neighbours as any other cell.
/// </summary>
internal static class SWFieldGeometry
{
    private const float Tau = MathF.PI * 2f;
    private const float RootThreeOverTwo = 0.8660254f;
    private static readonly Color Ray = Color.FromSrgb(Color.FromHex("#43cfff"));
    private static readonly Color Particle = Color.FromSrgb(Color.FromHex("#ffb341"));

    internal static int CellCount(float radius, bool particle)
    {
        var count = Math.Max(24, (int) MathF.Ceiling(Tau * radius / 0.9f));
        if ((count & 1) != 0)
            count++;
        return particle ? count * 2 : count;
    }

    /// <summary>Returns generator-local cell vertices without allocating.</summary>
    internal static int BuildCell(float radius, bool particle, int column, int row, int count, Span<Vector2> result)
    {
        var step = Tau * radius / count;
        var centerU = column * step;
        var halfHeight = particle ? step * 0.52f : step / 1.5f * RootThreeOverTwo;
        var centerV = (row * 2 + (column & 1)) * halfHeight;
        if (particle)
        {
            result[0] = Polar(radius, centerU + step, centerV);
            result[1] = Polar(radius, centerU, centerV + halfHeight);
            result[2] = Polar(radius, centerU - step, centerV);
            result[3] = Polar(radius, centerU, centerV - halfHeight);
            return 4;
        }

        var side = step / 1.5f;
        for (var i = 0; i < 6; i++)
        {
            var a = Tau * i / 6f;
            result[i] = Polar(radius, centerU + MathF.Cos(a) * side, centerV + MathF.Sin(a) * side);
        }
        return 6;
    }

    private static Vector2 Polar(float radius, float along, float radial)
    {
        var angle = along / radius;
        return new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (radius + radial);
    }

    internal static void Build(Vector2 center, Angle rotation, float radius, bool particle, float time, float alpha,
        ReadOnlySpan<SWFieldImpact> impacts, Box2 bounds, List<DrawVertexUV2DColor> band,
        List<DrawVertexUV2DColor> fills, List<DrawVertexUV2DColor> lines, float detailFade = 1f, Vector2[]? cellBuffer = null)
    {
        var color = particle ? Particle : Ray;
        var count = CellCount(radius, particle);
        var rotationRadians = (float) rotation.Theta;
        var fadeForZoom = Math.Clamp(detailFade, 0f, 1f);
        var rows = particle ? 3 : 1;
        Span<Vector2> cell = cellBuffer ?? new Vector2[6];

        for (var column = 0; column < count; column++)
        {
            var angle = Tau * column / count;
            var worldAngle = angle + rotationRadians;
            var point = center + new Vector2(MathF.Cos(worldAngle), MathF.Sin(worldAngle)) * radius;
            if (!bounds.Contains(point))
                continue;

            var pulse = Pulse(angle, radius, impacts);
            for (var row = -rows; row <= rows; row++)
            {
                var vertices = BuildCell(radius, particle, column, row, count, cell);
                var centerDistance = (row * 2 + (column & 1)) *
                    (particle ? Tau * radius / count * 0.52f : Tau * radius / count / 1.5f * RootThreeOverTwo);
                var falloff = Math.Clamp(1f - MathF.Abs(centerDistance) / 1.7f, 0.05f, 1f);
                var flicker = 0.88f + 0.12f * MathF.Sin(time * 1.3f + column * 0.41f + row);
                var lineAlpha = alpha * fadeForZoom * falloff * (0.31f * flicker + 0.65f * pulse);
                var lineColor = color.WithAlpha(Math.Clamp(lineAlpha, 0f, 0.85f));
                // Each cell emits only its upper half. Neighbours supply the shared lower edges.
                for (var i = 0; i < vertices / 2; i++)
                {
                    Add(lines, center + rotation.RotateVec(cell[i]), lineColor);
                    Add(lines, center + rotation.RotateVec(cell[i + 1]), lineColor);
                }

                if (pulse <= 0.03f)
                    continue;
                var fillColor = color.WithAlpha(alpha * falloff * pulse * 0.29f);
                var anchor = center + rotation.RotateVec(cell[0]);
                for (var i = 1; i < vertices - 1; i++)
                {
                    Add(fills, anchor, fillColor);
                    Add(fills, center + rotation.RotateVec(cell[i]), fillColor);
                    Add(fills, center + rotation.RotateVec(cell[i + 1]), fillColor);
                }
            }
        }

        var segments = Math.Max(48, (int) MathF.Ceiling(Tau * radius / 0.55f));
        for (var i = 0; i < segments; i++)
        {
            var a = Tau * i / segments;
            var b = Tau * (i + 1) / segments;
            var mid = (a + b) * 0.5f;
            var midWorld = mid + rotationRadians;
            if (!bounds.Contains(center + new Vector2(MathF.Cos(midWorld), MathF.Sin(midWorld)) * radius))
                continue;
            var distance = MathF.Abs(MathF.Atan2(MathF.Sin(mid - time * 0.45f), MathF.Cos(mid - time * 0.45f)));
            var glint = Math.Clamp(1f - distance / 0.09f, 0f, 1f);
            var bright = alpha * Math.Clamp(0.62f + glint * 0.48f + Pulse(mid, radius, impacts) * 0.25f, 0f, 1f);
            AddStrip(band, center, rotationRadians, radius, a, b, -0.75f, -0.16f,
                color.WithAlpha(0f), color.WithAlpha(alpha * 0.08f));
            AddStrip(band, center, rotationRadians, radius, a, b, -0.16f, -0.025f,
                color.WithAlpha(alpha * 0.08f), color.WithAlpha(bright));
            AddStrip(band, center, rotationRadians, radius, a, b, -0.025f, 0.025f,
                color.WithAlpha(bright), color.WithAlpha(bright));
            AddStrip(band, center, rotationRadians, radius, a, b, 0.025f, 0.16f,
                color.WithAlpha(bright), color.WithAlpha(alpha * 0.08f));
            AddStrip(band, center, rotationRadians, radius, a, b, 0.16f, 0.75f,
                color.WithAlpha(alpha * 0.08f), color.WithAlpha(0f));
        }
    }

    private static float Pulse(float angle, float radius, ReadOnlySpan<SWFieldImpact> impacts)
    {
        var pulse = 0f;
        foreach (var impact in impacts)
        {
            if (impact.Age < 0f || impact.Age > 1.4f)
                continue;
            var hitAngle = MathF.Atan2(impact.Position.Y, impact.Position.X);
            var delta = angle - hitAngle;
            var arc = MathF.Abs(MathF.Atan2(MathF.Sin(delta), MathF.Cos(delta))) * radius;
            var direct = Math.Clamp(1f - arc / (impact.Heavy ? 2.5f : 1.4f), 0f, 1f) *
                         Math.Clamp(1f - impact.Age / 0.45f, 0f, 1f);
            var wave = Math.Clamp(1f - MathF.Abs(arc - impact.Age * 14f) / (impact.Heavy ? 2f : 1.1f), 0f, 1f) *
                       Math.Clamp(1f - impact.Age / 1.4f, 0f, 1f);
            pulse = Math.Max(pulse, Math.Max(direct, wave));
        }
        return pulse;
    }

    private static void AddStrip(List<DrawVertexUV2DColor> vertices, Vector2 center, float rotation, float radius,
        float a, float b, float inner, float outer, Color innerColor, Color outerColor)
    {
        var u = new Vector2(MathF.Cos(a + rotation), MathF.Sin(a + rotation));
        var v = new Vector2(MathF.Cos(b + rotation), MathF.Sin(b + rotation));
        var a0 = center + u * (radius + inner);
        var a1 = center + u * (radius + outer);
        var b0 = center + v * (radius + inner);
        var b1 = center + v * (radius + outer);
        Add(vertices, a0, innerColor);
        Add(vertices, a1, outerColor);
        Add(vertices, b1, outerColor);
        Add(vertices, a0, innerColor);
        Add(vertices, b1, outerColor);
        Add(vertices, b0, innerColor);
    }

    private static void Add(List<DrawVertexUV2DColor> vertices, Vector2 position, Color color) =>
        vertices.Add(new DrawVertexUV2DColor(position, color));
}

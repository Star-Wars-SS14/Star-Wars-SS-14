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
    private readonly List<DrawVertexUV2DColor> _band = new(16384);
    private readonly List<DrawVertexUV2DColor> _impactTriangles = new(10000);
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
            DrawImpacts(args, center, rotation, field, state, now, alpha);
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

    private void DrawImpacts(in OverlayDrawArgs args, Vector2 center, Angle rotation,
        SWFieldGeneratorComponent field, State state, TimeSpan now, float alpha)
    {
        _impactTriangles.Clear();
        var count = Math.Min(state.Impacts.Count, _impactBuffer.Length);
        for (var i = 0; i < count; i++)
        {
            var hit = state.Impacts[i];
            _impactBuffer[i] = new SWFieldImpact(hit.Position, (float) (now - hit.Time).TotalSeconds, hit.Heavy);
        }

        SWFieldGeometry.BuildImpacts(center, rotation, Math.Clamp(field.RadiusAt(now), 5f, 50f),
            field.Particle, alpha, _impactBuffer.AsSpan(0, count),
            args.WorldBounds.CalcBoundingBox(), _impactTriangles);
        if (_impactTriangles.Count != 0)
            args.WorldHandle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, Texture.White,
                CollectionsMarshal.AsSpan(_impactTriangles));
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
    private static readonly Color White = Color.FromSrgb(Color.FromHex("#effaff"));
    private static readonly Color RayRim = Color.FromSrgb(Color.FromHex("#dcefff"));
    private static readonly Color ParticleRim = Color.FromSrgb(Color.FromHex("#ffe5a7"));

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
                var calm = centerDistance > 0f ? 0.025f : 0.085f;
                var lineAlpha = alpha * fadeForZoom * falloff * (calm * flicker + 0.65f * pulse);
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
            var shimmer = 0.88f + 0.12f * MathF.Sin(mid * 7f - time * 0.5f);
            var bright = alpha * Math.Clamp((0.52f + glint * 0.3f + Pulse(mid, radius, impacts) * 0.25f) * shimmer, 0f, 0.9f);
            var rim = particle ? ParticleRim : RayRim;
            var u = new Vector2(MathF.Cos(a + rotationRadians), MathF.Sin(a + rotationRadians));
            var v = new Vector2(MathF.Cos(b + rotationRadians), MathF.Sin(b + rotationRadians));
            // Integer harmonics meet continuously at the seam and average to zero.
            u *= 1f + (0.045f * MathF.Sin(5f * a - time * 0.35f) +
                       0.025f * MathF.Sin(11f * a + time * 0.21f)) / radius;
            v *= 1f + (0.045f * MathF.Sin(5f * b - time * 0.35f) +
                       0.025f * MathF.Sin(11f * b + time * 0.21f)) / radius;
            var reflection = alpha * (0.025f + 0.035f * MathF.Pow(0.5f + 0.5f * MathF.Sin(mid * 8f + time * 0.4f), 4f));
            AddStrip(band, center, radius, u, v, -1.35f, -1.15f,
                rim.WithAlpha(0f), rim.WithAlpha(reflection));
            AddStrip(band, center, radius, u, v, -1.15f, -0.95f,
                rim.WithAlpha(reflection), rim.WithAlpha(0f));
            AddStrip(band, center, radius, u, v, -2.0f, -0.75f,
                color.WithAlpha(0f), color.WithAlpha(alpha * 0.035f));
            AddStrip(band, center, radius, u, v, -0.75f, -0.16f,
                color.WithAlpha(alpha * 0.035f), color.WithAlpha(alpha * 0.12f));
            AddStrip(band, center, radius, u, v, -0.16f, -0.025f,
                color.WithAlpha(alpha * 0.12f), color.WithAlpha(bright));
            AddStrip(band, center, radius, u, v, -0.025f, 0.025f,
                rim.WithAlpha(bright), rim.WithAlpha(bright));
            AddStrip(band, center, radius, u, v, 0.025f, 0.16f,
                color.WithAlpha(bright), color.WithAlpha(alpha * 0.08f));
            AddStrip(band, center, radius, u, v, 0.16f, 0.75f,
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
            var hitRadius = impact.Position.Length();
            var hitAngle = hitRadius > 0.0001f ? MathF.Atan2(impact.Position.Y, impact.Position.X) : angle;
            var delta = angle - hitAngle;
            var arc = MathF.Abs(MathF.Atan2(MathF.Sin(delta), MathF.Cos(delta))) * Math.Min(radius, hitRadius);
            var radial = radius - hitRadius;
            var distance = MathF.Sqrt(radial * radial + arc * arc);
            var direct = Math.Clamp(1f - distance / (impact.Heavy ? 2.5f : 1.4f), 0f, 1f) *
                         Math.Clamp(1f - impact.Age / 0.45f, 0f, 1f);
            var wave = Math.Clamp(1f - MathF.Abs(distance - impact.Age * 14f) / (impact.Heavy ? 2f : 1.1f), 0f, 1f) *
                       Math.Clamp(1f - impact.Age / 1.4f, 0f, 1f);
            pulse = Math.Max(pulse, Math.Max(direct, wave));
        }
        return pulse;
    }

    /// <summary>Appends the actual world-space impact triangles to a reusable buffer.</summary>
    internal static void BuildImpacts(Vector2 center, Angle rotation, float radius, bool particle, float alpha,
        ReadOnlySpan<SWFieldImpact> impacts, Box2 bounds, List<DrawVertexUV2DColor> triangles)
    {
        var tint = particle ? Particle : Ray;
        var white = White;
        if (alpha <= 0f)
            return;
        foreach (var impact in impacts)
        {
            var age = impact.Age;
            if (age < 0f || age > 1.4f)
                continue;
            var hit = center + rotation.RotateVec(impact.Position);
            var heavy = impact.Heavy;
            if (!heavy && age >= 0.8f)
                continue;
            var flash = Math.Clamp(1f - age / (heavy ? 0.55f : 0.3f), 0f, 1f);
            // Keep the contact legible through the first tenth of a second.
            flash = MathF.Sqrt(flash);
            var waveFade = Math.Clamp(1f - age / (heavy ? 1.4f : 0.8f), 0f, 1f);
            var waveRadius = age * (heavy ? 14f : 8f);
            var extent = Math.Max(waveRadius + 1.2f, heavy ? 3f : 1.6f);
            if (hit.X + extent < bounds.Left || hit.X - extent > bounds.Right ||
                hit.Y + extent < bounds.Bottom || hit.Y - extent > bounds.Top)
                continue;

            var core = heavy ? 0.48f : 0.23f;
            var halo = heavy ? 2.1f : 0.9f;
            var width = heavy ? 0.5f : 0.25f;
            const int segments = 48;
            var previous = Vector2.UnitX;
            for (var i = 1; i <= segments; i++)
            {
                var a = Tau * i / segments;
                var next = new Vector2(MathF.Cos(a), MathF.Sin(a));
                ImpactStrip(triangles, center, hit, radius, previous, next, 0f, core,
                    white.WithAlpha(alpha * flash * (heavy ? 0.95f : 0.8f)),
                    tint.WithAlpha(alpha * flash * (heavy ? 0.4f : 0.22f)));
                ImpactStrip(triangles, center, hit, radius, previous, next, core, halo,
                    tint.WithAlpha(alpha * flash * (heavy ? 0.4f : 0.22f)), tint.WithAlpha(0f));
                if (waveRadius > 0.04f && waveFade > 0f)
                {
                    ImpactStrip(triangles, center, hit, radius, previous, next, Math.Max(0f, waveRadius - width), waveRadius,
                        tint.WithAlpha(0f), tint.WithAlpha(alpha * waveFade * (heavy ? 0.58f : 0.32f)), true);
                    ImpactStrip(triangles, center, hit, radius, previous, next, waveRadius, waveRadius + width,
                        white.WithAlpha(alpha * waveFade * (heavy ? 0.5f : 0.24f)), tint.WithAlpha(0f), true);
                }
                previous = next;
            }

            // A fine tangent glint has a white centre and transparent tips.
            var radial = hit - center;
            var tangent = radial.LengthSquared() > 0.0001f
                ? Vector2.Normalize(new Vector2(-radial.Y, radial.X))
                : Vector2.UnitX;
            var normal = new Vector2(-tangent.Y, tangent.X);
            var glintLength = heavy ? 2.6f : 1.4f;
            var glintWidth = heavy ? 0.035f : 0.022f;
            var glintColor = white.WithAlpha(alpha * flash * (heavy ? 0.85f : 0.7f));
            var clear = white.WithAlpha(0f);
            Add(triangles, hit - tangent * glintLength, clear);
            Add(triangles, hit + normal * glintWidth, glintColor);
            Add(triangles, hit - normal * glintWidth, glintColor);
            Add(triangles, hit + tangent * glintLength, clear);
            Add(triangles, hit - normal * glintWidth, glintColor);
            Add(triangles, hit + normal * glintWidth, glintColor);

            var sparkFade = Math.Clamp(1f - age / (heavy ? 0.75f : 0.4f), 0f, 1f);
            var rotationOffset = particle ? 0.43f : 0.11f;
            var sparks = heavy ? 8 : 5;
            for (var i = 0; i < sparks; i++)
            {
                var a = rotationOffset + i * 2.3999632f + (i % 3 - 1) * age * 0.5f;
                var direction = new Vector2(MathF.Cos(a), MathF.Sin(a));
                var side = new Vector2(-direction.Y, direction.X);
                var speed = (heavy ? 4.0f : 2.8f) * (0.65f + (i % 4) * 0.18f);
                var basePoint = hit + direction * (core + age * speed);
                var length = (heavy ? 0.8f : 0.38f) * (0.55f + (i % 3) * 0.23f);
                var sparkWidth = (particle ? 0.025f : 0.018f) * (heavy ? 1.3f : 1f);
                var c = tint.WithAlpha(alpha * sparkFade * 0.75f);
                var tip = white.WithAlpha(alpha * sparkFade * 0.5f);
                Add(triangles, basePoint + side * sparkWidth, c);
                Add(triangles, basePoint - side * sparkWidth, c);
                Add(triangles, basePoint + direction * length, tip);
            }
        }
    }

    private static void ImpactStrip(List<DrawVertexUV2DColor> output, Vector2 center, Vector2 hit, float radius,
        Vector2 a, Vector2 b, float inner, float outer, Color innerColor, Color outerColor, bool surfaceOnly = false)
    {
        var a0 = hit + a * inner;
        var a1 = hit + a * outer;
        var b0 = hit + b * inner;
        var b1 = hit + b * outer;
        var radiusSquared = radius * radius;
        // Drop surface triangles that cross the boundary rather than projecting their
        // vertices onto it, which can create long, degenerate slivers.
        var includeFirst = true;
        var includeSecond = true;
        if (surfaceOnly)
        {
            if (Vector2.DistanceSquared(a0, center) > radiusSquared)
                return;
            includeFirst = Vector2.DistanceSquared(a1, center) <= radiusSquared;
            if (Vector2.DistanceSquared(b1, center) > radiusSquared)
                return;
            includeSecond = Vector2.DistanceSquared(b0, center) <= radiusSquared;
        }
        if (includeFirst)
        {
            Add(output, a0, innerColor);
            Add(output, a1, outerColor);
            Add(output, b1, outerColor);
        }
        if (includeSecond)
        {
            Add(output, a0, innerColor);
            Add(output, b1, outerColor);
            Add(output, b0, innerColor);
        }
    }

    private static void AddStrip(List<DrawVertexUV2DColor> vertices, Vector2 center, float radius,
        Vector2 u, Vector2 v, float inner, float outer, Color innerColor, Color outerColor)
    {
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

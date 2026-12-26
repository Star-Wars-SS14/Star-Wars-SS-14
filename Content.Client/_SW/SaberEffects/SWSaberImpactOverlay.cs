using System.Numerics;
using System.Runtime.InteropServices;
using Content.Shared._SW.SaberEffects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using ContentDrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._SW.SaberEffects;

public sealed class SWSaberImpactOverlay : Overlay
{
    private const float Lifetime = 0.46f;
    private const int MaxBursts = 48;
    private static readonly ProtoId<ShaderPrototype> Glow = "SWSaberGlow";
    private readonly SharedTransformSystem _transform;
    private readonly IGameTiming _timing;
    private readonly List<Burst> _bursts = new();
    private readonly List<DrawVertexUV2DColor> _vertices = new(16384);
    private ShaderInstance? _shader;
    private int _seed;
    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;

    public SWSaberImpactOverlay(IEntityManager entities, IGameTiming timing)
    {
        _transform = entities.System<SharedTransformSystem>();
        _timing = timing;
        ZIndex = (int) ContentDrawDepth.Effects;
    }
    public void Add(EntityCoordinates coordinates, Angle incoming, Angle outgoing, SWSaberImpactKind kind, Color color, Color? other)
    {
        var map = _transform.ToMapCoordinates(coordinates);
        if (map.MapId == MapId.Nullspace || !float.IsFinite(map.Position.X) || !float.IsFinite(map.Position.Y)) return;
        if (_bursts.Count >= MaxBursts) _bursts.RemoveAt(0);
        _bursts.Add(new Burst(map, incoming, outgoing, kind, color, other, _timing.RealTime, ++_seed));
    }
    protected override void FrameUpdate(FrameEventArgs args)
    {
        var now = _timing.RealTime;
        _bursts.RemoveAll(b => (now - b.Started).TotalSeconds >= Lifetime);
    }
    protected override void Draw(in OverlayDrawArgs args)
    {
        _vertices.Clear();
        var now = _timing.RealTime;
        var bounds = args.WorldAABB.Enlarged(1.3f);
        foreach (var b in _bursts)
        {
            var age = (float) (now - b.Started).TotalSeconds;
            if (b.Position.MapId != args.MapId || age < 0 || age >= Lifetime || !bounds.Contains(b.Position.Position)) continue;
            AppendFrame(_vertices, b.Position.Position, b.Incoming, b.Outgoing, b.Kind, b.Color, b.Other, age, b.Seed);
        }
        if (_vertices.Count == 0) return;
        var handle = args.WorldHandle;
        var previous = handle.GetShader();
        try
        {
            handle.UseShader(_shader ??= IoCManager.Resolve<IPrototypeManager>().Index(Glow).Instance());
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, Texture.White, CollectionsMarshal.AsSpan(_vertices));
        }
        finally { handle.UseShader(previous); }
    }

    // Geometry is independent of the world, for the visual harness.
    public static void AppendFrame(List<DrawVertexUV2DColor> vertices, Vector2 origin, Angle incoming, Angle outgoing,
        SWSaberImpactKind kind, Color color, Color? other, float age, int seed)
    {
        var lifetime = kind == SWSaberImpactKind.Strike ? 0.30f : Lifetime;
        if (age < 0f || age >= lifetime)
            return;

        var t = age / lifetime;
        var fade = (1f - t) * (1f - t);
        var flash = MathF.Max(0f, 1f - t * 5f);
        var travel = 1f - MathF.Exp(-3f * t);
        var primary = Color.FromSrgb(color);
        var secondary = Color.FromSrgb(other ?? color);
        var amber = Color.FromSrgb(new Color(1f, 0.53f, 0.17f));
        var input = incoming.ToVec();
        var output = outgoing.ToVec();
        if (!float.IsFinite(origin.X) || !float.IsFinite(origin.Y) || !float.IsFinite(age) ||
            !float.IsFinite(input.X) || !float.IsFinite(input.Y) || !float.IsFinite(output.X) || !float.IsFinite(output.Y))
            return;
        var scale = kind == SWSaberImpactKind.Strike ? 0.48f : kind == SWSaberImpactKind.Saber ? 0.8f : 1f;

        if (kind == SWSaberImpactKind.Blaster)
        {
            // Hold the contact long enough to read against the rotating block trail.
            var contact = MathF.Max(0f, 1f - age / 0.15f);
            Disc(vertices, origin, 0.40f, primary, contact * 0.8f);
            Disc(vertices, origin, 0.17f, Color.White, contact);
        }
        else
            DrawFlash(vertices, origin, primary, amber, flash, scale, kind == SWSaberImpactKind.Saber);
        switch (kind)
        {
            case SWSaberImpactKind.Saber:
                var tangent = Perp(input);
                DrawCorona(vertices, origin, tangent, secondary, travel * 0.8f, fade * 0.75f, 1f);
                DrawCorona(vertices, origin, -tangent, primary, travel, fade, -1f);
                break;
            case SWSaberImpactKind.Blaster:
                var deflection = MathF.Max(0f, 1f - age / 0.20f);
                Line(vertices, origin - input * 0.30f, origin, 0.055f, primary, deflection * 0.8f);
                Line(vertices, origin - input * 0.22f, origin, 0.022f, Color.White, deflection);
                Line(vertices, origin, origin + output * 0.38f, 0.065f, primary, deflection);
                Line(vertices, origin, origin + output * 0.29f, 0.025f, Color.White, deflection);
                break;
            case SWSaberImpactKind.Strike:
                var diagonal = Vector2.Normalize(input + Perp(input) * 0.7f);
                Line(vertices, origin - diagonal * 0.17f, origin + diagonal * 0.22f, 0.055f, primary, fade);
                break;
            default:
                Line(vertices, origin - input * 0.12f, origin + output * 0.20f, 0.045f, primary, flash);
                break;
        }
        DrawSparks(vertices, origin, input, output, kind, primary, secondary, amber, t, fade, seed, scale);
    }

    private static void DrawFlash(List<DrawVertexUV2DColor> v, Vector2 p, Color tint, Color warm,
        float flash, float scale, bool saber)
    {
        Disc(v, p, 0.47f * scale, tint, flash * (saber ? 0.75f : 0.42f));
        Disc(v, p, 0.23f * scale, warm, flash * 0.65f);
        Disc(v, p, 0.115f * scale, Color.White, flash);
        Spark(v, p, Vector2.UnitX, 0.64f * scale, 0.035f * scale, tint, flash * 0.7f);
        Spark(v, p, -Vector2.UnitX, 0.64f * scale, 0.035f * scale, tint, flash * 0.7f);
    }

    private static void DrawCorona(List<DrawVertexUV2DColor> v, Vector2 p, Vector2 direction, Color tint,
        float travel, float fade, float side)
    {
        var normal = Perp(direction);
        var last = p;
        for (var j = 1; j <= 6; j++)
        {
            var x = j / 6f;
            var point = p + direction * (0.64f * x * (0.55f + travel))
                          + normal * (MathF.Sin(x * 5f + side) * x * 0.13f);
            Line(v, last, point, 0.075f * (1f - x * 0.65f), tint, fade * (1f - x * 0.4f));
            Line(v, last, point, 0.018f * (1f - x * 0.5f), Color.White, fade * 0.8f);
            if (j == 2 || j == 4)
            {
                var branch = point + normal * side * (0.10f + x * 0.13f) + direction * 0.12f;
                Line(v, point, branch, 0.022f, tint, fade * 0.8f);
                Line(v, branch, branch + direction * 0.10f - normal * side * 0.04f, 0.012f, tint, fade * 0.55f);
            }
            last = point;
        }
    }

    private static void DrawSparks(List<DrawVertexUV2DColor> v, Vector2 p, Vector2 input, Vector2 output,
        SWSaberImpactKind kind, Color primary, Color secondary, Color amber, float t, float fade, int seed, float scale)
    {
        var state = unchecked((uint) seed) + 0x9e3779b9u;
        var count = kind == SWSaberImpactKind.Saber ? 23 : kind == SWSaberImpactKind.Blaster ? 15 : 12;
        for (var i = 0; i < count; i++)
        {
            var theta = Next(ref state) * MathF.Tau;
            var random = new Vector2(MathF.Cos(theta), MathF.Sin(theta));
            var axis = kind == SWSaberImpactKind.Strike ? input : output;
            var directed = kind == SWSaberImpactKind.Strike || kind == SWSaberImpactKind.Blaster;
            if (kind == SWSaberImpactKind.Saber)
            {
                axis = Perp(input) * (i % 2 == 0 ? 1f : -1f);
                directed = true;
            }
            var spread = kind == SWSaberImpactKind.Blaster ? 0.42f : 0.65f;
            var dir = directed ? Vector2.Normalize(axis * 0.85f + random * spread) : random;
            var speed = (0.32f + Next(ref state) * 0.95f) * scale;
            var localTime = Math.Clamp(t * (0.8f + Next(ref state) * 0.5f), 0f, 1f);
            var distance = 1f - MathF.Exp(-3f * localTime);
            var length = (0.09f + Next(ref state) * 0.25f) * scale * (1f - localTime * 0.5f);
            var longSpark = kind == SWSaberImpactKind.Saber && i % 7 == 0;
            if (longSpark)
                length *= 2f;
            var sparkFade = kind == SWSaberImpactKind.Blaster ? (1f - t) * (1f - t * 0.5f) :
                longSpark ? fade * MathF.Max(0f, 1f - t * 3f) : fade;
            var pos = p + dir * (0.06f + speed * distance) + new Vector2(0, -0.15f * localTime * localTime);
            var tint = kind == SWSaberImpactKind.Physical ? amber : kind == SWSaberImpactKind.Saber ?
                (i % 2 == 0 ? primary : secondary) : i % 4 == 0 ? amber : primary;
            Spark(v, pos, dir, length, (0.025f + Next(ref state) * 0.025f) * scale, tint, sparkFade);
            if (kind == SWSaberImpactKind.Saber && i % 5 == 0 && t < 0.6f)
                Line(v, pos - dir * length * 0.5f, pos + Perp(dir) * 0.08f, 0.012f, tint, fade * 0.6f);
        }
    }

    private static float Next(ref uint state)
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return (state & 0x00ffffff) / 16777216f;
    }

    private static void Spark(List<DrawVertexUV2DColor> v, Vector2 head, Vector2 dir, float length,
        float width, Color tint, float alpha)
    {
        var tail = head - dir * length;
        var shoulder = head - dir * length * 0.18f;
        var normal = Perp(dir) * width;
        var transparent = tint.WithAlpha(0f);
        var bright = Color.InterpolateBetween(tint, Color.White, 0.65f).WithAlpha(alpha);
        Triangle(v, tail, transparent, shoulder - normal, transparent, shoulder, bright);
        Triangle(v, tail, transparent, shoulder, bright, shoulder + normal, transparent);
        Triangle(v, shoulder - normal, transparent, head, transparent, shoulder, bright);
        Triangle(v, shoulder, bright, head, transparent, shoulder + normal, transparent);
    }
    private static Vector2 Perp(Vector2 d) => new(-d.Y, d.X);
    private static void Triangle(List<DrawVertexUV2DColor> v, Vector2 a, Color ca, Vector2 b, Color cb, Vector2 c, Color cc)
    {
        v.Add(new(a, ca));
        v.Add(new(b, cb));
        v.Add(new(c, cc));
    }
    private static void Line(List<DrawVertexUV2DColor> v, Vector2 a, Vector2 b, float width, Color color, float alpha)
    {
        var delta = b - a;
        if (delta.LengthSquared() < 0.000001f || alpha <= 0f) return;
        var n = Perp(Vector2.Normalize(delta)) * width;
        var edge = color.WithAlpha(0f);
        var core = Color.InterpolateBetween(color, Color.White, 0.35f).WithAlpha(alpha);
        Triangle(v, a - n, edge, a, core, b, core);
        Triangle(v, a - n, edge, b, core, b - n, edge);
        Triangle(v, a, core, a + n, edge, b + n, edge);
        Triangle(v, a, core, b + n, edge, b, core);
    }
    private static void Disc(List<DrawVertexUV2DColor> v, Vector2 p, float radius, Color color, float alpha)
    {
        if (alpha <= 0f) return;
        var center = color.WithAlpha(alpha);
        var edge = color.WithAlpha(0f);
        for (var i = 0; i < 12; i++)
        {
            var a = i * MathF.Tau / 12;
            var b = (i + 1) * MathF.Tau / 12;
            Triangle(v, p, center, p + new Vector2(MathF.Cos(a), MathF.Sin(a)) * radius, edge,
                p + new Vector2(MathF.Cos(b), MathF.Sin(b)) * radius, edge);
        }
    }
    private readonly record struct Burst(MapCoordinates Position, Angle Incoming, Angle Outgoing, SWSaberImpactKind Kind,
        Color Color, Color? Other, TimeSpan Started, int Seed);
}

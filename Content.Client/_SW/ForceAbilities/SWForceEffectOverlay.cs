using System.Numerics;
using Content.Shared._SW.ForceAbilities;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Timing;
using static System.MathF;

namespace Content.Client._SW.ForceAbilities;

/// <summary>Short-lived world effects. Only the two ends of a drain follow separate entities.</summary>
internal sealed class SWForceEffectOverlay(
    IEntityManager entities,
    IGameTiming timing,
    List<SWForceEffectsSystem.Cue> cues) : Overlay
{
    private static readonly Color Gold = Color.FromHex("#ffdc7e");
    private static readonly Color Ice = Color.FromHex("#7beaff");
    private static readonly Color Crimson = Color.FromHex("#ff4147");
    private static readonly Color Violet = Color.FromHex("#ca74ff");
    private const int ArcSteps = 40;
    private readonly Vector2[] _vertices = new Vector2[(ArcSteps + 1) * 2];
    private readonly SharedTransformSystem _transform = entities.System<SharedTransformSystem>();

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (cues.Count == 0)
            return;

        var viewport = args.WorldBounds.Enlarged(8);
        foreach (var cue in cues)
        {
            if (!entities.TryGetComponent(cue.Target, out TransformComponent? target) || target.MapID != args.MapId)
                continue;

            var p = _transform.GetWorldPosition(target);
            if (!viewport.Contains(p))
                continue;

            var age = (float) (timing.CurTime - cue.Started).TotalSeconds;
            if (age < 0 || age >= cue.Duration)
                continue;

            var source = p;
            if (cue.Effect == SWForceEffect.Drain)
            {
                if (!entities.TryGetComponent(cue.Source, out TransformComponent? from) || from.MapID != target.MapID)
                    continue;
                source = _transform.GetWorldPosition(from);
            }

            DrawCue(args.WorldHandle, cue, p, source, age);
        }
    }

    private void DrawCue(DrawingHandleWorld h, SWForceEffectsSystem.Cue cue, Vector2 p, Vector2 source, float age)
    {
        var t = age / cue.Duration;
        var a = Min(1, Min(age * 20, (cue.Duration - age) * 5));
        var phase = age * Tau;
        switch (cue.Effect)
        {
            case SWForceEffect.Armor:
                var radius = 0.63f + Sin(phase) * 0.025f;
                h.DrawCircle(p, radius, Ice.WithAlpha(a * 0.11f));
                Arc(h, p, radius, 0.055f, Ice.WithAlpha(0.35f * a));
                for (var i = 0; i < 3; i++)
                {
                    Arc(h, p, radius, 0.026f, Color.White.WithAlpha(0.8f * a), phase * 0.32f + i * Tau / 3, 1.24f);
                    Arc(h, p, radius, 0.022f, Gold.WithAlpha(0.5f * a), -phase + i * Tau / 3, 1.8f, 0.47f);
                }
                break;
            case SWForceEffect.ArmorHit:
                Arc(h, p, 0.35f + t * 0.43f, 0.1f * (1 - t), Ice.WithAlpha(a));
                Sparks(h, p, t, a, Ice);
                break;
            case SWForceEffect.Stasis:
                for (var i = 0; i < 3; i++)
                {
                    var center = p + Vector2.UnitY * (0.32f * (i - 1) + 0.06f * Sin(phase + i));
                    Arc(h, center, 0.52f, 0.08f, Gold.WithAlpha(0.24f * a), scaleY: 0.3f);
                    Arc(h, center, 0.52f, 0.042f, Gold.WithAlpha(a), phase + i * 2, 4.65f, 0.3f);
                    Glow(h, center + Unit(phase + i * 2) * new Vector2(0.52f, 0.156f), Gold, a);
                }
                break;
            case SWForceEffect.Meditation:
                var wave = age / 2f % 1;
                Arc(h, p, 0.55f + wave * 6.45f, 0.085f, Gold.WithAlpha(0.36f * a * (1 - wave)));
                Arc(h, p - Vector2.UnitY * 0.35f, 0.62f, 0.06f, Gold.WithAlpha(0.8f * a), phase, 5.3f, 0.4f);
                Motes(h, p, age, a, Gold, 14);
                break;
            case SWForceEffect.Inspire:
            case SWForceEffect.Fear:
                Motes(h, p, age, a, cue.Effect == SWForceEffect.Inspire ? Gold : Crimson, 6);
                break;
            case SWForceEffect.ProjectMetal:
            case SWForceEffect.ProjectStone:
                var metal = cue.Effect == SWForceEffect.ProjectMetal;
                var centerPoint = p + new Vector2(0.53f, -0.36f + t * 0.95f);
                Shard(h, centerPoint, phase, metal ? Ice : Gold, a);
                Motes(h, centerPoint, age, a, Ice, 4);
                break;
            case SWForceEffect.StunDroid:
            case SWForceEffect.Lightning:
                var charging = cue.Effect == SWForceEffect.Lightning;
                for (var i = 0; i < 3; i++)
                {
                    var origin = charging ? p + new Vector2((i % 2 - 0.5f) * 0.65f, 0.05f) : p;
                    var angle = i * 2.1f + Floor(age * 15) * 1.3f;
                    var length = charging ? 0.1f + 0.3f * t : 0.46f;
                    var last = origin;
                    for (var j = 1; j <= 5; j++)
                    {
                        var next = origin + Unit(angle + 0.5f * Sin(j * 18 + angle)) * length * (j / 5f);
                        h.DrawLine(last, next, Ice.WithAlpha(a));
                        last = next;
                    }
                    Glow(h, origin, charging ? Violet : Ice, a);
                }
                break;
            case SWForceEffect.Rescue:
            case SWForceEffect.Charge:
                var color = cue.Effect == SWForceEffect.Rescue ? Ice : Crimson;
                var delta = p - cue.StartPosition;
                for (var i = 0; i < 7; i++)
                {
                    var offset = new Vector2(0, 0.11f * (i - 3));
                    var tail = p + offset - delta * (1 - t) * (1 - 0.18f * Abs(i - 3));
                    h.DrawLine(tail, p + offset, color.WithAlpha(0.58f * a));
                }
                Arc(h, p, 0.5f, 0.06f, color.WithAlpha(a * 0.65f), phase * 2, 4, 0.7f);
                break;
            case SWForceEffect.Scream:
                for (var i = 0; i < 3; i++)
                {
                    var front = t * 5 - i * 0.55f;
                    if (front > 0.1f)
                        Arc(h, cue.StartPosition, front, 0.085f, Crimson.WithAlpha(a * (0.8f - i * 0.2f)),
                            cue.Direction - PI / 4, PI / 2);
                }
                break;
            case SWForceEffect.Drain:
                var normal = new Vector2(p.Y - source.Y, source.X - p.X);
                normal /= Max(1, normal.Length());
                for (var i = 0; i < 3; i++)
                {
                    var last = p;
                    var tint = i == 1 ? Violet : Crimson;
                    for (var j = 1; j <= 24; j++)
                    {
                        var f = j / 24f;
                        var next = Vector2.Lerp(p, source, f) + normal * (0.28f * Sin(f * PI) * Sin(9 * f - 2 * phase + i * 2));
                        h.DrawLine(last, next, tint.WithAlpha(a * 0.72f));
                        if (j == 1 + (int) ((age * 1.4f + i / 3f) % 1 * 24))
                            Glow(h, next, tint, a);
                        last = next;
                    }
                }
                break;
            case SWForceEffect.Wound:
                for (var i = 0; i < 5; i++)
                {
                    var d = Unit(i * Tau / 5);
                    h.DrawLine(p + d * (0.5f * (1 - t)), p + d * 0.06f, Crimson.WithAlpha(a));
                }
                Glow(h, p, Crimson, a);
                break;
            case SWForceEffect.Impact:
                Sparks(h, p, t, a, Gold);
                break;
        }
    }

    private void Shard(DrawingHandleWorld h, Vector2 p, float spin, Color color, float a)
    {
        var d = Unit(spin) * 0.18f;
        var n = new Vector2(-d.Y, d.X) * 0.75f;
        var vertices = _vertices.AsSpan(0, 4);
        vertices[0] = p - d;
        vertices[1] = p - n;
        vertices[2] = p + d;
        vertices[3] = p + n * 0.7f;
        h.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, vertices, Color.DarkGray.WithAlpha(a));
        h.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, vertices[..3], color.WithAlpha(a * 0.64f));
        h.DrawLine(p - n, p + d, Color.White.WithAlpha(a));
    }

    private static void Glow(DrawingHandleWorld h, Vector2 p, Color tint, float a)
    {
        h.DrawCircle(p, 0.098f, tint.WithAlpha(a * 0.24f));
        h.DrawCircle(p, 0.043f, tint.WithAlpha(a));
    }

    private static void Sparks(DrawingHandleWorld h, Vector2 p, float t, float a, Color color)
    {
        for (var i = 0; i < 12; i++)
        {
            var d = Unit(i * Tau / 12) * (0.5f + i % 4 * 0.14f);
            h.DrawLine(p + d * t, p + d * (t + 0.18f), color.WithAlpha(a));
        }
    }

    private static void Motes(DrawingHandleWorld h, Vector2 p, float age, float a, Color color, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var f = (age + i * 0.618f) % 1;
            var point = p + new Vector2(0.48f * Sin(i * 7.5f + age * 2), f - 0.34f);
            h.DrawCircle(point, 0.036f, color.WithAlpha(a * Sin(f * PI)));
        }
    }

    private static Vector2 Unit(float angle) => new(Cos(angle), Sin(angle));

    private void Arc(DrawingHandleWorld h, Vector2 p, float r, float width, Color color,
        float start = 0, float sweep = Tau, float scaleY = 1)
    {
        Span<Vector2> band = _vertices;
        for (var i = 0; i <= ArcSteps; i++)
        {
            var v = Unit(start + sweep * i / ArcSteps) * new Vector2(1, scaleY);
            band[2 * i] = p + v * (r - 0.5f * width);
            band[2 * i + 1] = p + v * (r + 0.5f * width);
        }
        h.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, band, color);
    }
}

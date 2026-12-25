using System.Numerics;
using Content.Shared.Item.ItemToggle.Components;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using ContentDrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._SW.SaberEffects;

/// <summary>Bounded, reusable geometry for motion ribbons. Geometry functions accept explicit pose and time.</summary>
public sealed class SWSaberTrailOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> Glow = "SWSaberGlow";

    private const int Segments = 20;
    private const int Lanes = 5;
    private static readonly ushort[] Indices = MakeIndices();
    private readonly DrawVertexUV2DColor[] _vertices = new DrawVertexUV2DColor[(Segments + 1) * Lanes];
    private readonly IEntityManager _entities;
    private readonly SharedTransformSystem _transform;
    private readonly IGameTiming _timing;
    private readonly List<Swing> _swings = new();
    internal readonly List<SWSaberFlightTrail> Flights = new();
    private ShaderInstance? _shader;
    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;

    public SWSaberTrailOverlay(IEntityManager entities, IGameTiming timing)
    {
        _entities = entities;
        _transform = entities.System<SharedTransformSystem>();
        _timing = timing;
        ZIndex = (int) ContentDrawDepth.Effects;
    }

    internal void AddSwing(EntityUid user, EntityUid weapon, MapId map, Angle aim, float sweep, float length, bool dual,
        bool heavy, Color color, TimeSpan now)
    {
        if (_swings.Count >= 64) _swings.RemoveAt(0);
        _swings.Add(new Swing(user, weapon, map, aim, sweep, length, dual, heavy, color, now));
    }

    internal void Prune(TimeSpan now)
    {
        _swings.RemoveAll(s => (now - s.Start).TotalSeconds > 0.38);
        Flights.RemoveAll(f => f.Ended is {} end && (now - end).TotalSeconds > 0.18);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var old = handle.GetShader();
        try
        {
            _shader ??= IoCManager.Resolve<IPrototypeManager>().Index(Glow).Instance();
            handle.UseShader(_shader);
            var now = _timing.RealTime;
            foreach (var swing in _swings)
            {
                if (!_entities.TryGetComponent(swing.Weapon, out ItemToggleComponent? toggle) || !toggle.Activated || swing.Map != args.MapId || !_entities.TryGetComponent(swing.User, out TransformComponent? xform) || xform.MapID != swing.Map)
                    continue;
                var origin = _transform.GetWorldPosition(xform);
                if (!args.WorldAABB.Enlarged(2f).Contains(origin)) continue;
                DrawSwing(handle, origin, swing.Aim, swing.Sweep, swing.Length, swing.Dual, swing.Heavy, swing.Color,
                    (float) (now - swing.Start).TotalSeconds);
            }
            foreach (var flight in Flights)
            {
                if (flight.Map != args.MapId || flight.Count < 2 || !_entities.TryGetComponent(flight.Entity, out ItemToggleComponent? flightToggle) || !flightToggle.Activated) continue;
                if (!args.WorldAABB.Enlarged(3f).Contains(flight.Positions[flight.Count - 1])) continue;
                DrawFlight(handle, flight, now);
            }
        }
        finally { handle.UseShader(old); }
    }

    internal void DrawSwing(DrawingHandleWorld handle, Vector2 origin, Angle aim, float rawSweep, float length,
        bool dual, bool heavy, Color color, float age)
    {
        if (age < 0 || age > 0.38f)
            return;
        var sweep = MathF.Abs(rawSweep) < 0.01f ? 1.3f : rawSweep;
        for (var side = 0; side < (dual ? 2 : 1); side++)
        {
            var direction = aim + new Angle(side * MathF.PI);
            if (heavy)
                DrawWide(handle, origin, direction, sweep, length, color, age);
            else
                DrawThrust(handle, origin, direction, sweep, length, color, age);
        }
    }

    private void DrawThrust(DrawingHandleWorld h, Vector2 origin, Angle aim, float sweep, float length, Color color, float age)
    {
        var extend = Smooth((age - 0.035f) / 0.075f);
        var retract = Smooth((age - 0.115f) / 0.13f);
        var fade = 1f - Smooth((age - 0.14f) / 0.20f);
        var direction = aim + new Angle(MathF.CopySign(0.23f * (1f - extend) - 0.08f * retract, sweep));
        var dir = direction.ToWorldVec();
        var normal = new Vector2(-dir.Y, dir.X);
        var reach = 0.60f + 0.40f * extend - 0.24f * retract;
        for (var i = 0; i <= Segments; i++)
        {
            var f = i / (float) Segments;
            var taper = Smooth(f * 6f) * Smooth((1f - f) * 7f);
            var bend = MathF.Sin(f * MathF.PI) * (1f - extend) * 0.12f;
            SetVertex(i, origin + dir * (length * reach * (0.25f + 0.75f * f)) + normal * bend,
                normal, 0.12f * taper, color, fade * taper * 0.95f);
        }
        h.DrawPrimitives(DrawPrimitiveTopology.TriangleList, Texture.White, Indices, _vertices);
        // Curved residual filament is displaced behind the accelerating point.
        for (var i = 0; i <= Segments; i++)
        {
            var f = i / (float) Segments;
            var taper = Smooth(f * 4f) * Smooth((1f - f) * 5f);
            var angle = aim + new Angle(MathF.CopySign((1f - f) * 0.48f * extend, sweep));
            var d = angle.ToWorldVec();
            SetVertex(i, origin + d * length * (0.64f + 0.34f * f) * reach,
                new Vector2(-d.Y, d.X), 0.055f * taper, color, fade * extend * taper * 0.48f);
        }
        h.DrawPrimitives(DrawPrimitiveTopology.TriangleList, Texture.White, Indices, _vertices);
    }

    private void DrawWide(DrawingHandleWorld h, Vector2 origin, Angle aim, float sweep, float length, Color color, float age)
    {
        var progress = Smooth((age - 0.035f) / 0.145f);
        var fade = 1f - Smooth((age - 0.16f) / 0.22f);
        var head = -0.07f * Smooth(age / 0.035f) + 1.07f * progress;
        var tail = MathF.Max(0f, head - 0.72f * (1f - 0.55f * Smooth((age - 0.18f) / 0.2f)));
        // Broad translucent asymmetric veil and a much narrower cutting edge.
        for (var layer = 0; layer < 3; layer++)
        {
            for (var i = 0; i <= Segments; i++)
            {
                var f = i / (float) Segments;
                var p = tail + (head - tail) * f;
                var d = (aim + new Angle(sweep * (0.5f - p))).ToWorldVec();
                var taper = Smooth(f * 4f) * Smooth((1f - f) * 7f);
                var radius = length * (0.83f + 0.12f * f + 0.025f * MathF.Sin(p * 7f));
                var width = layer == 0 ? 0.19f : layer == 1 ? 0.045f : 0.016f;
                var shift = layer == 0 ? -0.09f : layer == 1 ? 0.04f : -0.17f;
                SetVertex(i, origin + d * (radius + shift), d, width * taper, color,
                    fade * taper * (layer == 0 ? 0.22f : layer == 1 ? 0.8f : 0.3f) * (0.25f + 0.75f * f));
            }
            h.DrawPrimitives(DrawPrimitiveTopology.TriangleList, Texture.White, Indices, _vertices);
        }
        var blade = (aim + new Angle(sweep * (0.5f - head))).ToWorldVec();
        var normal = new Vector2(-blade.Y, blade.X);
        for (var i = 0; i <= Segments; i++)
        {
            var f = i / (float) Segments;
            var taper = Smooth(f * 7f) * Smooth((1f - f) * 9f);
            SetVertex(i, origin + blade * (length * (0.30f + 0.68f * f)), normal,
                0.075f * taper, color, fade * taper * 0.85f);
        }
        h.DrawPrimitives(DrawPrimitiveTopology.TriangleList, Texture.White, Indices, _vertices);
    }

    private void DrawFlight(DrawingHandleWorld handle, SWSaberFlightTrail flight, TimeSpan now)
    {
        var collapse = flight.Ended is {} end ? 1f - Smooth((float)(now - end).TotalSeconds / 0.18f) : 1f;
        var last = flight.Positions[flight.Count - 1];
        for (var side = 0; side < (flight.DoubleBlade ? 2 : 1); side++)
        for (var lane = 0; lane < 2; lane++)
        {
            for (var i = 0; i <= Segments; i++)
            {
                var f = i / (float) Segments;
                var t = f * (flight.Count - 1);
                var index = Math.Min((int)t, flight.Count - 2);
                var blend = t - index;
                var pos = Vector2.Lerp(flight.Positions[index], flight.Positions[index + 1], blend);
                var sampleAge = (float)(now - flight.Times[index]).TotalSeconds;
                var duration = flight.Returning ? 0.28f : 0.5f;
                var alpha = Math.Clamp(1f - sampleAge / duration, 0, 1) * collapse * Smooth(f * 4f);
                var dir = flight.Rotations[index].ToWorldVec() * (side == 0 ? 1f : -1f);
                var normal = new Vector2(-dir.Y, dir.X);
                pos = Vector2.Lerp(last, pos, collapse) + dir * flight.Length * (lane == 0 ? 0.34f : 0.75f) * collapse;
                SetVertex(i, pos, normal, (lane == 0 ? 0.11f : 0.045f) * alpha, flight.Color,
                    alpha * (flight.Returning ? 0.65f : 0.43f));
            }
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, Texture.White, Indices, _vertices);
        }
        // Swept blade surface follows recorded orientations, from the blade root to its tip.
        for (var side = 0; side < (flight.DoubleBlade ? 2 : 1); side++)
        {
            for (var i = 0; i <= Segments; i++)
            {
                var f = i / (float) Segments;
                var t = f * (flight.Count - 1);
                var index = Math.Min((int)t, flight.Count - 2);
                var pos = Vector2.Lerp(flight.Positions[index], flight.Positions[index + 1], t - index);
                var age = (float)(now - flight.Times[index]).TotalSeconds;
                var alpha = Math.Clamp(1f - age / (flight.Returning ? 0.28f : 0.5f), 0, 1) * collapse * Smooth(f * 4f);
                var direction = flight.Rotations[index].ToWorldVec() * (side == 0 ? 1f : -1f);
                pos = Vector2.Lerp(last, pos, collapse);
                var glow = Color.FromSrgb(flight.Color);
                for (var lane = 0; lane < Lanes; lane++)
                {
                    var radius = 0.22f + lane * 0.18f;
                    var intensity = lane == 0 || lane == Lanes - 1 ? 0f : 0.14f;
                    _vertices[i * Lanes + lane] = new(pos + direction * flight.Length * radius * collapse,
                        glow.WithAlpha(alpha * intensity));
                }
            }
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, Texture.White, Indices, _vertices);
        }
    }

    private static float Smooth(float value)
    {
        var t = Math.Clamp(value, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private void SetVertex(int index, Vector2 center, Vector2 normal, float width, Color color, float alpha)
    {
        var n = index * Lanes;
        var glow = Color.FromSrgb(color);
        var core = Color.FromSrgb(Color.InterpolateBetween(color, Color.White, 0.88f));
        _vertices[n] = new(center - normal * width, glow.WithAlpha(0));
        _vertices[n + 1] = new(center - normal * width * 0.4f, glow.WithAlpha(alpha * 0.6f));
        _vertices[n + 2] = new(center, core.WithAlpha(alpha));
        _vertices[n + 3] = new(center + normal * width * 0.4f, glow.WithAlpha(alpha * 0.6f));
        _vertices[n + 4] = new(center + normal * width, glow.WithAlpha(0));
    }

    private static ushort[] MakeIndices()
    {
        var indices = new ushort[Segments * (Lanes - 1) * 6];
        var n = 0;
        for (var s = 0; s < Segments; s++)
        for (var l = 0; l < Lanes - 1; l++)
        {
            var a = s * Lanes + l;
            var b = a + Lanes;
            indices[n++] = (ushort)a; indices[n++] = (ushort)(a + 1); indices[n++] = (ushort)b;
            indices[n++] = (ushort)(a + 1); indices[n++] = (ushort)(b + 1); indices[n++] = (ushort)b;
        }
        return indices;
    }

    private readonly record struct Swing(EntityUid User, EntityUid Weapon, MapId Map, Angle Aim, float Sweep, float Length,
        bool Dual, bool Heavy, Color Color, TimeSpan Start);
}

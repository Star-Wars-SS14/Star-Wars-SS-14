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
    private readonly IGameTiming _timing;
    private readonly Dictionary<EntityUid, HeldTrail> _held = new();
    private readonly List<EntityUid> _expired = new();
    internal readonly List<SWSaberFlightTrail> Flights = new();
    private ShaderInstance? _shader;
    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;

    public SWSaberTrailOverlay(IEntityManager entities, IGameTiming timing)
    {
        _entities = entities;
        _timing = timing;
        ZIndex = (int) ContentDrawDepth.Effects;
    }

    internal void SampleHeld(EntityUid weapon, MapId map, Vector2 center, SWSaberPose pose, float length,
        bool dual, Color color, TimeSpan now, bool behind)
    {
        var direction = pose.Blade.ToWorldVec();
        if (!float.IsFinite(center.X) || !float.IsFinite(center.Y) ||
            !float.IsFinite(pose.Grip.X) || !float.IsFinite(pose.Grip.Y) ||
            !float.IsFinite(direction.X) || !float.IsFinite(direction.Y) ||
            !float.IsFinite(length) || !float.IsFinite(pose.Trail) || !float.IsFinite(pose.Guard))
            return;
        var strength = Math.Clamp(pose.Trail, 0f, 1f);
        var guard = Math.Clamp(pose.Guard, 0f, 1f);
        if (!_held.TryGetValue(weapon, out var trail))
        {
            if (strength <= 0.001f || _held.Count >= 64) return;
            _held[weapon] = trail = new HeldTrail();
        }
        else if (strength <= 0.001f && (now - trail.LastVisible).TotalSeconds > 0.20)
        {
            _held.Remove(weapon);
            return;
        }
        if (strength > 0.001f) trail.LastVisible = now;
        var root = center + pose.Grip;
        if (trail.Count > 0 && (trail.Map != map || Vector2.DistanceSquared(root, trail.Roots[trail.Count - 1]) > 4f || now < trail.Last))
            trail.Count = 0;
        if (trail.Count > 0 && guard > 0.001f && trail.Guards[trail.Count - 1] > 0.001f)
        {
            var previous = trail.Directions[trail.Count - 1];
            var current = pose.Blade.ToWorldVec();
            var turn = MathF.Atan2(previous.X * current.Y - previous.Y * current.X, Vector2.Dot(previous, current));
            if (MathF.Abs(turn) > 2.1f || (now - trail.Times[trail.Count - 1]).TotalSeconds > 0.12)
                trail.Count = 0;
        }
        trail.Behind = behind;
        trail.Map = map;
        trail.Color = color;
        trail.Length = length;
        trail.Dual = dual;
        trail.Last = now;
        // Bound both the sampling rate and retained history, even on very fast clients.
        if (trail.Count > 0 && (now - trail.Times[trail.Count - 1]).TotalSeconds < 0.012)
            return;
        if (trail.Count == HeldTrail.Capacity)
        {
            Array.Copy(trail.Roots, 1, trail.Roots, 0, --trail.Count);
            Array.Copy(trail.Directions, 1, trail.Directions, 0, trail.Count);
            Array.Copy(trail.Times, 1, trail.Times, 0, trail.Count);
            Array.Copy(trail.Strengths, 1, trail.Strengths, 0, trail.Count);
            Array.Copy(trail.Guards, 1, trail.Guards, 0, trail.Count);
        }
        var n = trail.Count++;
        trail.Roots[n] = root;
        trail.Directions[n] = pose.Blade.ToWorldVec();
        trail.Times[n] = now;
        trail.Strengths[n] = strength;
        trail.Guards[n] = guard;
    }

    internal void ClearHeld(EntityUid weapon) => _held.Remove(weapon);

    internal void Prune(TimeSpan now)
    {
        _expired.Clear();
        foreach (var (weapon, trail) in _held)
            if ((now - trail.Last).TotalSeconds > 0.25 || (now - trail.LastVisible).TotalSeconds > 0.20 || !_entities.EntityExists(weapon))
                _expired.Add(weapon);
        foreach (var weapon in _expired) _held.Remove(weapon);
        Flights.RemoveAll(f => f.Ended is {} end && now - end > SWSaberMotionSystem.CatchTimeout);
    }

    protected override void Draw(in OverlayDrawArgs args) => DrawPass(args, false);

    internal void DrawPass(in OverlayDrawArgs args, bool behind)
    {
        var handle = args.WorldHandle;
        var old = handle.GetShader();
        try
        {
            _shader ??= IoCManager.Resolve<IPrototypeManager>().Index(Glow).Instance();
            handle.UseShader(_shader);
            var now = _timing.RealTime;
            foreach (var (weapon, trail) in _held)
            {
                if (trail.Behind != behind || trail.Map != args.MapId || trail.Count < 2 || (now - trail.LastVisible).TotalSeconds > 0.20 ||
                    !_entities.TryGetComponent(weapon, out ItemToggleComponent? toggle) || !toggle.Activated ||
                    !args.WorldAABB.Enlarged(2f).Contains(trail.Roots[trail.Count - 1])) continue;
                DrawHeld(handle, trail, now);
            }
            if (behind) return;
            foreach (var flight in Flights)
            {
                if (flight.Ended is {} ended && (now - ended).TotalSeconds >= 0.18) continue;
                if (flight.Map != args.MapId || flight.Count < 2 || !_entities.TryGetComponent(flight.Entity, out ItemToggleComponent? flightToggle) || !flightToggle.Activated) continue;
                if (!args.WorldAABB.Enlarged(3f).Contains(flight.Positions[flight.Count - 1])) continue;
                DrawFlight(handle, flight, now);
            }
        }
        finally { handle.UseShader(old); }
    }

    private void DrawHeld(DrawingHandleWorld handle, HeldTrail trail, TimeSpan now)
    {
        var end = trail.Times[trail.Count - 1];
        var start = now - TimeSpan.FromSeconds(0.20);
        if (start < trail.Times[0])
            start = trail.Times[0];
        if (start >= end)
            return;

        for (var side = 0; side < (trail.Dual ? 2 : 1); side++)
        {
            var index = 0;
            for (var i = 0; i <= Segments; i++)
            {
                var sampleTime = start + TimeSpan.FromTicks((end - start).Ticks * i / Segments);
                while (index < trail.Count - 2 && trail.Times[index + 1] < sampleTime)
                    index++;
                var interval = (trail.Times[index + 1] - trail.Times[index]).Ticks;
                var blend = interval > 0
                    ? Math.Clamp((float)(sampleTime - trail.Times[index]).Ticks / interval, 0f, 1f)
                    : 0f;
                var root = Vector2.Lerp(trail.Roots[index], trail.Roots[index + 1], blend);
                var guard = trail.Guards[index] + (trail.Guards[index + 1] - trail.Guards[index]) * blend;
                var first = trail.Directions[index];
                var second = trail.Directions[index + 1];
                var turn = MathF.Atan2(first.X * second.Y - first.Y * second.X, Vector2.Dot(first, second));
                var angle = turn * blend;
                var dir = new Vector2(first.X * MathF.Cos(angle) - first.Y * MathF.Sin(angle),
                    first.X * MathF.Sin(angle) + first.Y * MathF.Cos(angle));
                dir *= side == 0 ? 1f : -1f;
                var age = (float)(now - sampleTime).TotalSeconds;
                var strength = trail.Strengths[index] + (trail.Strengths[index + 1] - trail.Strengths[index]) * blend;
                if (guard > 0.001f)
                {
                    SetGuardVertices(i, root, dir, trail.Length, trail.Color, age, guard * strength);
                    continue;
                }
                var alpha = Math.Clamp(1f - age / 0.20f, 0f, 1f) * strength * 0.28f;
                var glow = Color.FromSrgb(trail.Color);
                for (var lane = 0; lane < Lanes; lane++)
                {
                    var radius = lane == 3 ? 0.96f : lane == 4 ? 1.03f : 0.18f + lane * 0.25f;
                    // Concentrate the bright edge at the tip; the rest remains a colored afterglow.
                    var intensity = lane switch
                    {
                        1 => 0.30f,
                        2 => 0.85f,
                        3 => 1.8f + 1.2f * strength,
                        _ => 0f,
                    };
                    var tint = lane == 3 ? Color.FromSrgb(Color.InterpolateBetween(trail.Color, Color.White, 0.65f)) : glow;
                    _vertices[i * Lanes + lane] = new(root + dir * trail.Length * radius, tint.WithAlpha(alpha * intensity));
                }
            }
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, Texture.White, Indices, _vertices);
        }
    }

    private void SetGuardVertices(int index, Vector2 root, Vector2 direction, float length, Color color, float age, float strength)
    {
        // 0.14 s of a 0.48 s revolution leaves about 105 degrees of recorded arc.
        var tail = Smooth(Math.Clamp(1f - age / 0.14f, 0f, 1f));
        var head = 0.55f + 0.45f * Smooth(Math.Clamp(age / 0.012f, 0f, 1f));
        var alpha = tail * head * strength;
        var glow = Color.FromSrgb(color);
        var edge = Color.FromSrgb(Color.InterpolateBetween(color, Color.White, 0.72f));
        var n = index * Lanes;
        _vertices[n] = new(root + direction * length * 0.20f, glow.WithAlpha(0f));
        _vertices[n + 1] = new(root + direction * length * 0.48f, glow.WithAlpha(alpha * 0.16f));
        _vertices[n + 2] = new(root + direction * length * 0.76f, glow.WithAlpha(alpha * 0.38f));
        _vertices[n + 3] = new(root + direction * length * 0.96f, edge.WithAlpha(alpha * 0.72f));
        _vertices[n + 4] = new(root + direction * length * 1.04f, glow.WithAlpha(0f));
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
                InterpolateFlightSample(flight, index, blend, out var pos, out var rotation, out var length, out var sampleTime);
                var sampleAge = (float)(now - sampleTime).TotalSeconds;
                var duration = flight.Returning ? 0.28f : 0.5f;
                var alpha = Math.Clamp(1f - sampleAge / duration, 0, 1) * collapse * Smooth(f * 4f);
                var dir = rotation.ToWorldVec() * (side == 0 ? 1f : -1f);
                var normal = new Vector2(-dir.Y, dir.X);
                pos = Vector2.Lerp(last, pos, collapse) + dir * length * (lane == 0 ? 0.34f : 0.75f) * collapse;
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
                InterpolateFlightSample(flight, index, t - index, out var pos, out var rotation, out var length, out var sampleTime);
                var age = (float)(now - sampleTime).TotalSeconds;
                var alpha = Math.Clamp(1f - age / (flight.Returning ? 0.28f : 0.5f), 0, 1) * collapse * Smooth(f * 4f);
                var direction = rotation.ToWorldVec() * (side == 0 ? 1f : -1f);
                pos = Vector2.Lerp(last, pos, collapse);
                var glow = Color.FromSrgb(flight.Color);
                for (var lane = 0; lane < Lanes; lane++)
                {
                    var radius = 0.22f + lane * 0.18f;
                    var intensity = lane == 0 || lane == Lanes - 1 ? 0f : 0.14f;
                    _vertices[i * Lanes + lane] = new(pos + direction * length * radius * collapse,
                        glow.WithAlpha(alpha * intensity));
                }
            }
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, Texture.White, Indices, _vertices);
        }
    }

    internal static void InterpolateFlightSample(SWSaberFlightTrail flight, int index, float blend,
        out Vector2 position, out Angle rotation, out float length, out TimeSpan time)
    {
        position = Vector2.Lerp(flight.Positions[index], flight.Positions[index + 1], blend);
        var first = flight.Rotations[index].ToWorldVec();
        var second = flight.Rotations[index + 1].ToWorldVec();
        var delta = MathF.Atan2(first.X * second.Y - first.Y * second.X, Vector2.Dot(first, second));
        rotation = flight.Rotations[index] + new Angle(delta * blend);
        length = flight.Lengths[index] + (flight.Lengths[index + 1] - flight.Lengths[index]) * blend;
        time = flight.Times[index] + TimeSpan.FromTicks((long)((flight.Times[index + 1] - flight.Times[index]).Ticks * blend));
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

    private sealed class HeldTrail
    {
        public const int Capacity = 32;
        public readonly Vector2[] Roots = new Vector2[Capacity];
        public readonly Vector2[] Directions = new Vector2[Capacity];
        public readonly TimeSpan[] Times = new TimeSpan[Capacity];
        public readonly float[] Strengths = new float[Capacity];
        public readonly float[] Guards = new float[Capacity];
        public int Count;
        public MapId Map;
        public Color Color;
        public float Length;
        public bool Dual;
        public bool Behind;
        public TimeSpan Last;
        public TimeSpan LastVisible;
    }
}

/// <summary>Renders held trails behind living sprites when the held saber is behind its owner.</summary>
public sealed class SWSaberBackTrailOverlay : Overlay
{
    private readonly SWSaberTrailOverlay _trails;
    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;

    public SWSaberBackTrailOverlay(SWSaberTrailOverlay trails)
    {
        _trails = trails;
        ZIndex = (int) ContentDrawDepth.BelowMobs;
    }

    protected override void Draw(in OverlayDrawArgs args) => _trails.DrawPass(args, true);
}

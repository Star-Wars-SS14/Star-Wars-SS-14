using System.Numerics;
using Content.Client.Resources;
using Content.Shared._SW.Artillery;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Maths;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._SW.Artillery;

public sealed partial class OrbitalStrikeOverlaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    private OrbitalStrikeOverlay _overlay = default!;
    public override void Initialize()
    {
        base.Initialize();
        _overlay = new OrbitalStrikeOverlay(EntityManager);
        _overlays.AddOverlay(_overlay);
    }
    public override void Shutdown()
    {
        _overlays.RemoveOverlay(_overlay);
        base.Shutdown();
    }
}

public sealed partial class OrbitalStrikeOverlay : Overlay
{
    private readonly Vector2[] _vertices = new Vector2[96];

    private static readonly Color BeamGlow = Color.FromHex("#43ffb5");
    private static readonly Color BeamMint = Color.FromHex("#54ffb7");
    private static readonly Color BeamGreen = Color.FromHex("#22dc83");
    private static readonly Color BeamBright = Color.FromHex("#53ffad");
    private static readonly Color BeamCore = Color.FromHex("#b9ffdb");
    private static readonly Color ImpactGlow = Color.FromHex("#ffb642");
    private static readonly Color DustColor = Color.FromHex("#a98c65");
    private static readonly Color DebrisColor = Color.FromHex("#fff5ba");

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IResourceCache _resources = default!;
    private readonly IEntityManager _entities;
    private readonly SharedTransformSystem _transform;
    private Texture? _burst;
    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public OrbitalStrikeOverlay(IEntityManager entities)
    {
        IoCManager.InjectDependencies(this);
        _entities = entities;
        _transform = entities.System<SharedTransformSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        DrawAirstrikes(args);
        var query = _entities.EntityQueryEnumerator<SWOrbitalStrikeComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var strike, out var xform))
        {
            if (!strike.Active || !strike.HasValidSchedule || xform.MapID != args.MapId)
                continue;
            var t = (float) (_timing.CurTime - strike.StartedAt - _entities.System<MetaDataSystem>().GetPauseTime(uid)).TotalSeconds;
            var origin = _transform.GetWorldPosition(xform);
            if (t < 0 || t > strike.ImpactAt(strike.Impacts.Length - 1) + 2.5f || !args.WorldBounds.Enlarged(40).Contains(origin))
                continue;
            var rotation = xform.GridUid is {} grid ? _transform.GetWorldRotation(grid) : default;
            _burst ??= _resources.GetTexture(new ResPath("/Textures/_SW/Effects/Orbital/burst.png"));
            DrawFrame(args.WorldHandle, _burst, origin, rotation, strike, t, args.WorldBounds);
        }
    }

    public void DrawFrame(DrawingHandleWorld h, Texture burst, Vector2 origin, Angle gridRotation, SWOrbitalStrikeComponent strike, float t, Box2Rotated? viewport = null)
    {
        if (!strike.HasValidSchedule)
            return;

        var visible = viewport?.Enlarged(8);
        var boltBounds = viewport?.Enlarged(12);
        for (var i = 0; i < strike.Impacts.Length; i++)
        {
            var age = t - strike.ImpactAt(i);
            if (age < 0 || age >= 1.35f || !strike.HasFired(i))
                continue;

            var target = origin + gridRotation.RotateVec(strike.Impacts[i]);
            if (visible == null || visible.Value.Contains(target))
                DrawBurst(h, burst, target, age, i, i == strike.Impacts.Length - 1);
        }
        for (var i = 0; i < strike.Impacts.Length; i++)
        {
            var target = origin + gridRotation.RotateVec(strike.Impacts[i]);
            var dt = t - strike.ImpactAt(i);
            var final = i == strike.Impacts.Length - 1;
            var near = visible == null || visible.Value.Contains(target);
            if (near && dt > (final ? -4.2f : -1.5f) && dt < 0)
                DrawTarget(h, target, -dt, t, final);
            var source = target + new Vector2(-40 + (i % 7 - 3) * 2f, 70);
            if (near && dt > -0.8f && dt < 0)
            {
                var charge = Math.Clamp((dt + 0.8f) / 0.8f, 0, 1);
                h.DrawCircle(target, 0.36f * charge, Color.Lime.WithAlpha(0.13f * charge));
                h.DrawCircle(target, 0.1f * charge, Color.White.WithAlpha(0.65f * charge));
            }
            if ((boltBounds == null || boltBounds.Value.Contains(target)) && dt > -0.28f && dt < (final ? 0.25f : 0.18f))
            {
                DrawBolt(h, source, target, dt, final);
                if (final)
                    DrawBolt(h, source + new Vector2(12, 0), target, dt, true);
            }
            if (near && dt >= 0 && dt < 2.5f && strike.HasFired(i))
                DrawImpact(h, target, dt, i, final);
        }
    }

    private static void DrawBurst(DrawingHandleWorld h, Texture texture, Vector2 target, float age, int index, bool final)
    {
        const int frameSize = 384;
        var frame = Math.Min(24, (int) (age / 1.35f * 25));
        var left = frame % 5 * frameSize;
        var top = frame / 5 * frameSize;
        var region = new UIBox2(left + 0.5f, top + 0.5f, left + frameSize - 0.5f, top + frameSize - 0.5f);
        var size = final ? 11.5f : 8f + index % 4 * 0.5f;
        var rotation = (index * 1.77f) % MathF.Tau;
        h.SetTransform(Matrix3x2.CreateRotation(rotation) * Matrix3x2.CreateTranslation(target));
        h.DrawTextureRectRegion(texture, Box2.CenteredAround(Vector2.Zero, new Vector2(size, size)), subRegion: region);
        h.SetTransform(Matrix3x2.Identity);
    }

    private void Beam(DrawingHandleWorld h, Vector2 a, Vector2 b, float widthA, float widthB, Color color)
    {
        var delta = b - a;
        if (delta.LengthSquared() < 0.00001f)
            return;
        var n = Vector2.Normalize(new Vector2(-delta.Y, delta.X));
        var v = _vertices.AsSpan(0, 6);
        v[0] = a + n * widthA; v[1] = a - n * widthA; v[2] = b + n * widthB;
        v[3] = b + n * widthB; v[4] = a - n * widthA; v[5] = b - n * widthB;
        h.DrawPrimitives(DrawPrimitiveTopology.TriangleList, v, color);
    }
    private void DrawBolt(DrawingHandleWorld h, Vector2 muzzle, Vector2 target, float dt, bool final)
    {
        var head = Vector2.Lerp(muzzle, target, Math.Clamp((dt + 0.28f) / 0.28f, 0, 1));
        var alpha = dt > 0 ? Math.Clamp(1 - dt / 0.18f, 0, 1) : 1;
        var coreAlpha = dt > 0 ? Math.Clamp(1 - dt / (final ? 0.25f : 0.18f), 0, 1) : 1;
        var scale = final ? 1.5f : 1f;
        Beam(h, muzzle, head, 0.74f * scale, 0.6f * scale, BeamGlow.WithAlpha(0.06f * alpha));
        Beam(h, muzzle, head, 0.5f * scale, 0.42f * scale, BeamMint.WithAlpha(0.12f * alpha));
        Beam(h, muzzle, head, 0.32f * scale, 0.27f * scale, BeamGreen.WithAlpha(0.28f * alpha));
        Beam(h, muzzle, head, 0.19f * scale, 0.16f * scale, BeamBright.WithAlpha(0.6f * alpha));
        Beam(h, muzzle, head, 0.09f * scale, 0.08f * scale, BeamCore.WithAlpha(0.9f * alpha));
        Beam(h, muzzle, head, 0.04f * scale, 0.04f * scale, Color.White.WithAlpha(coreAlpha));
    }
    private void DrawTarget(DrawingHandleWorld h, Vector2 p, float remaining, float t, bool final)
    {
        var r = (0.38f + remaining * 0.3f) * (final ? 1.25f : 1f);
        var lines = _vertices.AsSpan(0, 48);
        for (var i = 0; i < 24; i++)
        {
            var a = i * MathF.Tau / 24 + t * 0.35f;
            var b = a + MathF.Tau / 40;
            lines[i * 2] = p + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r;
            lines[i * 2 + 1] = p + new Vector2(MathF.Cos(b), MathF.Sin(b)) * r;
        }
        h.DrawPrimitives(DrawPrimitiveTopology.LineList, lines, Color.Orange.WithAlpha(0.8f));
        for (var i = 0; i < 24; i++)
        {
            var a = i * MathF.Tau / 24 - t * 0.6f;
            var b = a + MathF.Tau / 50;
            lines[i * 2] = p + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r * 0.65f;
            lines[i * 2 + 1] = p + new Vector2(MathF.Cos(b), MathF.Sin(b)) * r * 0.65f;
        }
        h.DrawPrimitives(DrawPrimitiveTopology.LineList, lines, Color.Lime.WithAlpha(0.45f));
        if (final)
        {
            var outer = 0.65f + remaining * 0.42f;
            for (var i = 0; i < 24; i++)
            {
                var a = i * MathF.Tau / 24 + t * 0.22f;
                var b = a + MathF.Tau / 45;
                lines[i * 2] = p + new Vector2(MathF.Cos(a), MathF.Sin(a)) * outer;
                lines[i * 2 + 1] = p + new Vector2(MathF.Cos(b), MathF.Sin(b)) * outer;
            }
            h.DrawPrimitives(DrawPrimitiveTopology.LineList, lines, Color.Yellow.WithAlpha(0.6f));
        }
        h.DrawCircle(p, 0.06f, Color.OrangeRed.WithAlpha(0.9f));
        for (var i = 0; i < 4; i++)
        {
            var a = i * MathF.PI / 2;
            var d = new Vector2(MathF.Cos(a), MathF.Sin(a));
            h.DrawLine(p + d * (r + 0.08f), p + d * (r + 0.3f), Color.Orange);
        }
    }
    private void DrawImpact(DrawingHandleWorld h, Vector2 p, float dt, int seed, bool final)
    {
        var power = final ? 1.35f : 1f;
        var flash = Math.Clamp(1 - dt / 0.5f, 0, 1);
        var bloom = Math.Clamp((dt + 0.06f) / 0.12f, 0, 1);
        for (var layer = 0; layer < 7; layer++)
        {
            var radius = power * bloom * (2.9f - layer * 0.35f);
            h.DrawCircle(p, radius, ImpactGlow.WithAlpha(flash * 0.045f));
        }
        if (flash > 0)
        {
            h.DrawCircle(p, power * bloom * 0.55f, Color.White.WithAlpha(flash * 0.9f));
            var flare = _vertices.AsSpan(0, 24);
            for (var i = 0; i < 8; i++)
            {
                var angle = i * 2.4f + seed * 0.37f;
                var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                var side = new Vector2(-direction.Y, direction.X);
                var length = (0.6f + (i * 13 % 7) * 0.16f) * power * bloom;
                flare[i * 3] = p + side * 0.06f;
                flare[i * 3 + 1] = p - side * 0.06f;
                flare[i * 3 + 2] = p + direction * length;
            }
            h.DrawPrimitives(DrawPrimitiveTopology.TriangleList, flare, Color.Yellow.WithAlpha(flash * 0.65f));
        }
        var wave = Math.Clamp(1 - dt / 0.65f, 0, 1);
        if (wave > 0)
        {
            var progress = Math.Clamp(dt / 0.5f, 0, 1);
            var radius = (final ? 5.2f : 4f) * (1 - (1 - progress) * (1 - progress));
            var ring = _vertices.AsSpan(0, 96);
            for (var i = 0; i < 16; i++)
            {
                var a = i * MathF.Tau / 16;
                var b = (i + 1) * MathF.Tau / 16;
                var da = new Vector2(MathF.Cos(a), MathF.Sin(a));
                var db = new Vector2(MathF.Cos(b), MathF.Sin(b));
                var inner = Math.Max(0, radius - 0.12f * wave);
                var n = i * 6;
                ring[n] = p + da * inner;
                ring[n + 1] = p + da * radius;
                ring[n + 2] = p + db * radius;
                ring[n + 3] = p + da * inner;
                ring[n + 4] = p + db * radius;
                ring[n + 5] = p + db * inner;
            }
            h.DrawPrimitives(DrawPrimitiveTopology.TriangleList, ring, Color.Orange.WithAlpha(wave * 0.8f));
        }
        if (dt > 0.08f && dt < 1.5f)
        {
            var progress = Math.Clamp(dt / 0.6f, 0, 1);
            var radius = (final ? 5.2f : 4f) * (1 - (1 - progress) * (1 - progress));
            var alpha = Math.Clamp((1.5f - dt) / 1.1f, 0, 1);
            var dust = _vertices.AsSpan(0, 72);
            for (var i = 0; i < 24; i++)
            {
                var angle = i * MathF.Tau / 24 + seed * 0.23f;
                var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                var tangent = new Vector2(-direction.Y, direction.X);
                var irregularity = 0.7f + (i * 17 % 9) * 0.07f;
                var center = p + direction * radius * irregularity;
                var width = 0.22f + (i % 3) * 0.09f;
                dust[i * 3] = center - tangent * width;
                dust[i * 3 + 1] = center + tangent * width;
                dust[i * 3 + 2] = center + direction * (0.28f + (i % 4) * 0.12f);
            }
            h.DrawPrimitives(DrawPrimitiveTopology.TriangleList, dust, DustColor.WithAlpha(alpha * 0.32f));
        }
        if (dt < 0.45f)
            h.DrawCircle(p, power * (0.65f + dt), Color.Orange.WithAlpha((1 - dt / 0.45f) * 0.25f));
        if (dt < 0.25f)
            h.DrawCircle(p, power * (0.3f + dt * 2), Color.White.WithAlpha((1 - dt / 0.25f) * 0.75f));
        if (dt > 1.1f)
            return;
        var sparks = _vertices.AsSpan(0, 24);
        for (var i = 0; i < 12; i++)
        {
            var a = i * 2.399f + seed * 0.73f;
            var d = new Vector2(MathF.Cos(a), MathF.Sin(a));
            var speed = 0.8f + ((i * 37 + seed * 11) % 9) * 0.15f;
            var distance = dt * speed * power;
            sparks[i * 2] = p + d * distance;
            sparks[i * 2 + 1] = p + d * (distance + 0.12f + (i % 3) * 0.07f);
        }
        h.DrawPrimitives(DrawPrimitiveTopology.LineList, sparks, Color.Orange.WithAlpha(1 - dt / 1.1f));
        var debris = _vertices.AsSpan(0, 24);
        for (var i = 0; i < 8; i++)
        {
            var a = i * 2.4f + seed;
            var speed = 0.9f + (i % 4) * 0.35f;
            var position = p + new Vector2(MathF.Cos(a) * speed * dt, MathF.Sin(a) * speed * dt + dt * 0.5f);
            var size = power * (0.05f + (i % 3) * 0.025f) * (1 - dt / 1.1f);
            debris[i * 3] = position + new Vector2(0, size * 2);
            debris[i * 3 + 1] = position + new Vector2(-size, -size);
            debris[i * 3 + 2] = position + new Vector2(size, -size);
        }
        h.DrawPrimitives(DrawPrimitiveTopology.TriangleList, debris, DebrisColor.WithAlpha(1 - dt / 1.1f));
    }
}

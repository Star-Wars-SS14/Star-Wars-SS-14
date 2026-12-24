using System.Numerics;
using Content.Client.Resources;
using Content.Shared._SW.StarshipCrash;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Maths;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._SW.StarshipCrash;

public sealed partial class SWStarshipCrashOverlaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    private SWStarshipCrashOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new SWStarshipCrashOverlay(EntityManager);
        _overlays.AddOverlay(_overlay);
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay(_overlay);
        base.Shutdown();
    }
}

/// <summary>Stateless, time-derived crash art: late arrivals see the same phase without particle entities.</summary>
public sealed partial class SWStarshipCrashOverlay : Overlay
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IResourceCache _resources = default!;
    private readonly IEntityManager _entities;
    private readonly SharedTransformSystem _transform;
    private readonly MetaDataSystem _metadata;
    private readonly Vector2[] _vertices = new Vector2[192];
    private Texture? _burst;
    private Texture? _transports;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public SWStarshipCrashOverlay(IEntityManager entities)
    {
        IoCManager.InjectDependencies(this);
        _entities = entities;
        _transform = entities.System<SharedTransformSystem>();
        _metadata = entities.System<MetaDataSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var query = _entities.EntityQueryEnumerator<SWStarshipCrashComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var crash, out var xform))
        {
            if (!crash.Active || xform.MapID != args.MapId || crash.ImpactDelay <= 0)
                continue;
            var t = (float) (_timing.CurTime - crash.StartedAt - _metadata.GetPauseTime(uid)).TotalSeconds;
            if (t < 0 || t > crash.ImpactDelay + 8f)
                continue;
            var origin = _transform.GetWorldPosition(xform);
            // The approach extends 36 tiles behind the marker; include it even when the impact is off screen.
            if (!args.WorldBounds.Enlarged(42).Contains(origin))
                continue;
            var rotation = xform.GridUid is {} grid ? (float) _transform.GetWorldRotation(grid).Theta : 0f;
            DrawFrame(args.WorldHandle, origin, rotation + crash.Heading, crash.Variant, crash.Seed, t, crash.ImpactDelay);
        }
    }

    public void DrawFrame(DrawingHandleWorld h, Vector2 impact, float heading, SWCrashVariant variant, int seed, float time, float delay)
    {
        var direction = new Vector2(MathF.Cos(heading), MathF.Sin(heading));
        var side = new Vector2(-direction.Y, direction.X);
        var age = time - delay;
        if (age < 0)
        {
            var progress = Math.Clamp(time / delay, 0f, 1f);
            var flight = Math.Clamp((time - (delay - 5.5f)) / 5.5f, 0f, 1f);
            if (flight <= 0f)
                return;
            var distance = 36f * (1f - MathF.Pow(flight, 1.18f));
            var ship = impact - direction * distance;
            var wobble = MathF.Sin(time * 2.4f + seed * 0.01f) * (0.05f + progress * 0.09f);
            var jerk = progress > 0.9f ? MathF.Sin((progress - 0.9f) * 55f) * 0.13f : 0f;
            var angle = heading + wobble + jerk;
            var scale = 0.65f + 0.35f * progress;
            var shadow = ship + new Vector2(3.5f, -5f) * (1f - flight);
            DrawShip(h, shadow, angle, scale, variant, Color.Black.WithAlpha(0.35f));
            var nose = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var lateral = new Vector2(-nose.Y, nose.X);
            DrawEngines(h, ship, nose, lateral, scale, variant, time, seed, 1f, true);
            DrawShip(h, ship, angle, scale, variant, Color.White);
            var damage = ship - nose * (0.8f * scale) + lateral * (0.65f * scale);
            DrawFlare(h, damage, 1.15f * scale, time * 0.65f + (seed & 7) * 0.1f, 0.45f);
            for (var i = 0; i < 7; i++)
            {
                var phase = (time * 1.4f + i * 0.39f + (seed & 7) * 0.1f) % 2.7f;
                var drift = MathF.Sin(time * 2f + i * 2.3f) * 0.15f;
                var start = damage - nose * (phase * 0.45f) + lateral * drift;
                var fade = 1f - phase / 2.7f;
                h.DrawLine(start, start - nose * (0.15f + phase * 0.25f) + lateral * (drift * 0.6f), Color.FromHex("#ffad58").WithAlpha(fade * 0.7f));
            }
        }
        else
        {
            if (age < 4f)
            {
                // Recreate the final heading and nozzle positions so the two trails persist in place.
                var finalWobble = MathF.Sin(delay * 2.4f + seed * 0.01f) * 0.14f;
                var finalJerk = MathF.Sin(5.5f) * 0.13f;
                var finalAngle = heading + finalWobble + finalJerk;
                var finalNose = new Vector2(MathF.Cos(finalAngle), MathF.Sin(finalAngle));
                var finalSide = new Vector2(-finalNose.Y, finalNose.X);
                DrawEngines(h, impact, finalNose, finalSide, 1f, variant, time, seed, 1f - age / 4f, false);
            }
            DrawImpact(h, impact, age, seed);
            DrawFragments(h, impact, heading, variant, age, seed);
        }
    }

    private void DrawEngines(DrawingHandleWorld h, Vector2 ship, Vector2 nose, Vector2 side, float scale, SWCrashVariant variant, float time, int seed, float opacity, bool flames)
    {
        // Atlas is 1024x512 per ship. Nozzles sit at x=0.04 and at the two engine centres.
        var engineSide = variant == SWCrashVariant.Republic ? 0.96f : variant == SWCrashVariant.Empire ? 0.6f : 0.72f;
        var engineBase = ship - nose * (3.68f * scale);
        if (variant == SWCrashVariant.Freighter)
            engineBase -= side * (0.24f * scale);
        for (var i = -1; i <= 1; i += 2)
        {
            var engine = engineBase + side * (i * engineSide * scale);
            DrawTrail(h, engine + nose * 1.3f, nose, side, time + i * 0.37f, 1f, seed + i * 13, opacity);
            if (!flames)
                continue;
            for (var n = 0; n < 12; n++)
            {
                var phase = (time * 2.1f + n * 0.23f + (seed & 15) * 0.03f) % 2.7f;
                var fade = 1f - phase / 2.7f;
                var offset = MathF.Sin(n * 2.4f + time * 3f) * (0.1f + phase * 0.1f);
                var start = engine - nose * (phase * 0.7f * scale) + side * (offset * scale);
                h.DrawLine(start, start - nose * ((0.15f + fade * 0.38f) * scale), Color.FromHex(n % 3 == 0 ? "#fff0ae" : "#ff7a2c").WithAlpha(fade * 0.8f));
            }
            // One failing nacelle leaves a darker, drifting smoke plume.
            if (i > 0)
                for (var n = 0; n < 8; n++)
                {
                    var phase = (time * 0.8f + n * 0.38f) % 3f;
                    var cloud = engine - nose * (0.4f + phase * 0.9f) + side * (0.12f * phase * MathF.Sin(n * 2f));
                    h.DrawCircle(cloud, 0.2f + phase * 0.12f, Color.FromHex("#292728").WithAlpha((1f - phase / 3f) * 0.22f));
                }
        }
    }

    private void DrawTrail(DrawingHandleWorld h, Vector2 ship, Vector2 direction, Vector2 side, float t, float progress, int seed, float opacity = 1f)
    {
        for (var i = 19; i >= 0; i--)
        {
            var phase = (t * (1.3f + progress) + i * 0.31f + (seed & 31) * 0.02f) % 6f;
            var drift = MathF.Sin(i * 2.17f + t * 1.2f) * phase * 0.18f;
            var p = ship - direction * (1.3f + phase * 1.45f) + side * drift;
            var alpha = (1f - phase / 6f) * (0.13f + progress * 0.12f) * opacity;
            h.DrawCircle(p, 0.25f + phase * 0.12f, Color.FromHex("#554f4d").WithAlpha(alpha));
            if (phase < 2.5f)
                h.DrawCircle(p, 0.08f + phase * 0.08f, Color.FromHex("#ff7228").WithAlpha(alpha * 1.7f));
        }
        for (var i = 0; i < 9; i++)
        {
            var phase = (t * 1.7f + i * 0.71f + (seed & 15) * 0.04f) % 4f;
            var p = ship - direction * (1.5f + phase * 1.3f) + side * (MathF.Sin(i * 4f) * phase * 0.3f);
            var fade = (1f - phase / 4f) * opacity;
            h.DrawLine(p, p - direction * (0.15f + fade * 0.35f), Color.FromHex("#ffbd5b").WithAlpha(fade * 0.8f));
            if (i % 3 == 0)
            {
                h.DrawCircle(p, 0.06f + fade * 0.05f, Color.FromHex("#f87838").WithAlpha(fade * 0.6f));
                var spin = t * (2f + i * 0.1f) + i;
                var axis = new Vector2(MathF.Cos(spin), MathF.Sin(spin)) * (0.13f + fade * 0.1f);
                var cross = new Vector2(-axis.Y, axis.X) * 0.5f;
                Triangle(h, p + axis, p - axis + cross, p - axis - cross, Color.FromHex("#c48f6b").WithAlpha(fade * 0.85f));
            }
        }
    }

    private void DrawShip(DrawingHandleWorld h, Vector2 p, float angle, float scale, SWCrashVariant variant, Color tint)
    {
        _transports ??= _resources.GetTexture(new ResPath("/Textures/_SW/Effects/StarshipCrash/transports.png"));
        var row = variant == SWCrashVariant.Republic ? 1 : variant == SWCrashVariant.Empire ? 2 : 0;
        var region = new UIBox2(0.5f, row * 512 + 0.5f, 1023.5f, row * 512 + 511.5f);
        h.SetTransform(Matrix3x2.CreateRotation(angle) * Matrix3x2.CreateTranslation(p));
        h.DrawTextureRectRegion(_transports, Box2.CenteredAround(Vector2.Zero, new Vector2(8f * scale, 4f * scale)), tint, region);
        h.SetTransform(Matrix3x2.Identity);
    }

    // Fragments use bounded atlas regions and analytic trajectories; no transient entities are created.
    private void DrawFragments(DrawingHandleWorld h, Vector2 impact, float heading, SWCrashVariant variant, float age, int seed)
    {
        _transports ??= _resources.GetTexture(new ResPath("/Textures/_SW/Effects/StarshipCrash/transports.png"));
        var row = variant == SWCrashVariant.Republic ? 1 : variant == SWCrashVariant.Empire ? 2 : 0;
        var forward = new Vector2(MathF.Cos(heading), MathF.Sin(heading));
        var side = new Vector2(-forward.Y, forward.X);
        for (var i = 0; i < 5; i++)
        {
            var lateral = (i - 2) * 0.75f;
            var landing = 1.6f + i * 0.22f;
            var t = Math.Min(age, landing);
            var motion = forward * (1.2f + i * 0.24f) + side * lateral;
            var ground = impact + motion * t;
            var arc = Math.Max(0f, t * (landing - t)) * (0.65f + i * 0.08f);
            var pos = ground + new Vector2(0, arc);
            var fade = Math.Clamp((4f - age) / 1.2f, 0f, 1f);
            if (fade > 0)
            {
                // Region centers vary across the original hull; alpha is retained from the atlas.
                var left = 120 + i * 145;
                var top = row * 512 + 145 + (i % 2) * 100;
                var region = new UIBox2(left + 0.5f, top + 0.5f, left + 150.5f, top + 95.5f);
                var angle = heading + age * (i % 2 == 0 ? 2.2f : -2.6f) + i;
                h.SetTransform(Matrix3x2.CreateRotation(angle) * Matrix3x2.CreateTranslation(pos));
                h.DrawTextureRectRegion(_transports, Box2.CenteredAround(Vector2.Zero, new Vector2(1.35f, 0.85f)), Color.White.WithAlpha(fade), region);
                h.SetTransform(Matrix3x2.Identity);
                DrawFlare(h, pos - motion * 0.12f, 1.1f, age * 0.7f + i * 0.19f, fade * 0.48f);
                for (var n = 0; n < 4; n++)
                {
                    var back = n * 0.22f;
                    var spark = pos - motion * back + side * (0.12f * MathF.Sin(age * 5f + n + i));
                    h.DrawLine(spark, spark - motion * 0.12f, Color.FromHex("#ffc17b").WithAlpha(fade * (0.7f - n * 0.12f)));
                }
            }
            var sinceLanding = age - landing;
            if (sinceLanding >= 0f && sinceLanding < 0.55f)
                DrawFlare(h, ground, 1.65f, sinceLanding / 0.55f, (1f - sinceLanding / 0.55f) * 0.55f);
            if (age < 8f)
            {
                var smokeFade = Math.Clamp((8f - age) / 5f, 0f, 1f);
                for (var n = 0; n < 3; n++)
                {
                    var drift = (age + n * 0.65f) % 3f;
                    var smoke = ground + side * (0.18f * MathF.Sin(i * 3f + n)) + new Vector2(0, drift * 0.32f);
                    h.DrawCircle(smoke, 0.25f + drift * 0.17f, Color.FromHex("#687078").WithAlpha(smokeFade * 0.1f * (1f - drift / 3f)));
                }
                var ember = ground + side * (MathF.Sin(age * 2f + i) * 0.12f);
                h.DrawLine(ember, ember + new Vector2(0.08f, 0.15f), Color.FromHex("#fbb46b").WithAlpha(smokeFade * 0.6f));
            }
        }
    }

    private void DrawFlare(DrawingHandleWorld h, Vector2 pos, float size, float phase, float opacity)
    {
        _burst ??= _resources.GetTexture(new ResPath("/Textures/_SW/Effects/Orbital/burst.png"));
        var frame = Math.Clamp((int) ((phase % 1f) * 25f), 0, 24);
        var x = frame % 5 * 384;
        var y = frame / 5 * 384;
        h.DrawTextureRectRegion(_burst, Box2.CenteredAround(pos, new Vector2(size, size)), Color.White.WithAlpha(opacity), new UIBox2(x + 0.5f, y + 0.5f, x + 383.5f, y + 383.5f));
    }

    private void DrawImpact(DrawingHandleWorld h, Vector2 p, float age, int seed)
    {
        if (age < 1.35f)
        {
            _burst ??= _resources.GetTexture(new ResPath("/Textures/_SW/Effects/Orbital/burst.png"));
            var frame = Math.Min(24, (int) (age / 1.35f * 25));
            var x = frame % 5 * 384;
            var y = frame / 5 * 384;
            h.DrawTextureRectRegion(_burst, Box2.CenteredAround(p, new Vector2(10f, 10f)), subRegion: new UIBox2(x + 0.5f, y + 0.5f, x + 383.5f, y + 383.5f));
        }
        if (age < 1.4f)
        {
            var fade = 1f - age / 1.4f;
            Ring(h, p, 0.5f + 7f * (1f - fade * fade), 0.18f * fade, Color.FromHex("#ffb35a").WithAlpha(fade * 0.65f), 0, false);
            h.DrawCircle(p, 2.6f + age, Color.FromHex("#ff822d").WithAlpha(fade * 0.14f));
            h.DrawCircle(p, 0.65f + age, Color.FromHex("#fff0c5").WithAlpha(Math.Max(0, 0.65f - age * 1.8f)));
        }
        for (var i = 0; i < 24; i++)
        {
            var a = i * 2.399f + (seed & 255) * 0.07f;
            var d = new Vector2(MathF.Cos(a), MathF.Sin(a));
            var speed = 1.1f + i % 5 * 0.55f;
            if (age < 2.1f)
            {
                var fade = 1f - age / 2.1f;
                var pos = p + d * age * speed;
                h.DrawLine(pos, pos - d * (0.1f + fade * 0.4f), Color.FromHex("#ffc16b").WithAlpha(fade));
            }
            var smokeAge = age - i % 5 * 0.12f;
            if (smokeAge < 0 || smokeAge >= 8f)
                continue;
            var smokeFade = Math.Min(1f, smokeAge * 2f) * (1f - smokeAge / 8f);
            var cloud = p + d * (0.7f + smokeAge * (0.2f + i % 4 * 0.09f)) + new Vector2(0, smokeAge * 0.13f);
            h.DrawCircle(cloud, 0.35f + smokeAge * 0.15f, Color.FromHex("#5e5752").WithAlpha(smokeFade * 0.14f));
            if (smokeAge < 3f)
                h.DrawCircle(cloud, 0.15f + smokeAge * 0.08f, Color.FromHex("#ed7738").WithAlpha(smokeFade * (1f - smokeAge / 3f) * 0.22f));
        }
    }

    private void Ring(DrawingHandleWorld h, Vector2 p, float radius, float width, Color color, float rotation, bool dashed)
    {
        var count = 0;
        for (var i = 0; i < 32; i++)
        {
            if (dashed && i % 2 == 1)
                continue;
            var a = rotation + i * MathF.Tau / 32f;
            var b = rotation + (i + 1) * MathF.Tau / 32f;
            var da = new Vector2(MathF.Cos(a), MathF.Sin(a));
            var db = new Vector2(MathF.Cos(b), MathF.Sin(b));
            var inner = Math.Max(0, radius - width);
            _vertices[count++] = p + da * inner; _vertices[count++] = p + da * radius; _vertices[count++] = p + db * radius;
            _vertices[count++] = p + da * inner; _vertices[count++] = p + db * radius; _vertices[count++] = p + db * inner;
        }
        h.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _vertices.AsSpan(0, count), color);
    }

    private void Triangle(DrawingHandleWorld h, Vector2 a, Vector2 b, Vector2 c, Color color)
    {
        _vertices[0] = a; _vertices[1] = b; _vertices[2] = c;
        h.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _vertices.AsSpan(0, 3), color);
    }

}

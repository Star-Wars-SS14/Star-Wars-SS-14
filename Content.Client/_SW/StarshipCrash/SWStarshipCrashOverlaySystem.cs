using System.Numerics;
using Content.Client.Resources;
using Content.Shared._SW.StarshipCrash;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Maths;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Timing;
using Robust.Shared.Prototypes;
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
    [Dependency] private IPrototypeManager _prototypes = default!;
    private readonly IEntityManager _entities;
    private readonly SharedTransformSystem _transform;
    private readonly MetaDataSystem _metadata;
    private Texture? _burst;
    private Texture? _fragments;
    private bool _fragmentsLoaded;
    private Texture? _scrapPanel;
    private Texture? _scrapBent;
    private Texture? _scrapTube;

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
            if (!crash.Active || xform.MapID != args.MapId || crash.ImpactDelay <= 0 ||
                crash.Variant is not { } variant || !_prototypes.TryIndex(variant, out var ship))
                continue;
            var t = (float) (_timing.CurTime - crash.StartedAt - _metadata.GetPauseTime(uid)).TotalSeconds;
            if (t < 0 || t > crash.ImpactDelay + 8f)
                continue;
            var origin = _transform.GetWorldPosition(xform);
            // Include the approach and its world-space smoke even when the impact is off screen.
            if (!args.WorldBounds.Enlarged(150).Contains(origin))
                continue;
            var rotation = xform.GridUid is {} grid ? (float) _transform.GetWorldRotation(grid).Theta : 0f;
            DrawFrame(args.WorldHandle, origin, rotation + crash.Heading, ship, crash.Seed, t, crash.ImpactDelay);
        }
    }

    private const float FlightDuration = 5.5f;

    public void DrawFrame(DrawingHandleWorld h, Vector2 impact, float heading, SWStarshipCrashShipPrototype variant, int seed, float time, float delay)
    {
        var age = time - delay;
        if (age < -FlightDuration || age > 8f) return;
        var forward = new Vector2(MathF.Cos(heading), MathF.Sin(heading));
        var side = new Vector2(-forward.Y, forward.X);
        DrawFlightSmoke(h, impact, heading, variant, seed, age);
        DrawGroundScrape(h, impact, heading, seed, age);
        if (age < 0f)
        {
            FlightPose(impact, heading, seed, age, out var ship, out var angle, out var height);
            DrawShip(h, ship + new Vector2(1.8f, -2.4f) * height, angle, variant, Color.Black.WithAlpha(0.13f + 0.21f * (1f - height)));
            DrawShip(h, ship, angle, variant, Color.White);
            DrawEngineSparks(h, ship, angle, variant, seed, age);
            DrawWingDamage(h, ship, angle, age, seed);
        }
        else
        {
            var slide = Math.Min(age, 0.5f);
            var sliding = impact + forward * (7.2f * (slide - slide * slide));
            if (age < 0.5f)
                DrawShip(h, sliding, heading, variant, Color.White.WithAlpha(Math.Clamp((0.5f - age) / 0.23f, 0f, 1f)));
            DrawFragments(h, impact, forward, side, heading, age, seed);
            DrawImpact(h, impact, forward, side, age, seed);
        }
    }

    private static void FlightPose(Vector2 impact, float heading, int seed, float age, out Vector2 position, out float angle, out float height)
    {
        var f = Math.Clamp((age + FlightDuration) / FlightDuration, 0f, 1f);
        var remaining = 1f - f;
        var forward = new Vector2(MathF.Cos(heading), MathF.Sin(heading));
        var side = new Vector2(-forward.Y, forward.X);
        var instability = (seed & 1) == 0 ? 1f : -1f;
        var lateral = instability * remaining * f * (2.4f - 6f * f);
        var distance = 36f * remaining * (1.12f - 0.12f * remaining);
        angle = heading + instability * remaining * f * (0.22f - 0.55f * f);
        position = impact - forward * distance + side * lateral;
        var descent = Math.Clamp((age + FlightDuration) / (FlightDuration - 0.65f), 0f, 1f);
        height = 1f - descent * descent;
    }

    private static float Noise(int index, int seed)
    {
        unchecked
        {
            uint x = (uint) index * 747796405u + (uint) seed * 2891336453u + 277803737u;
            x = ((x >> (int) ((x >> 28) + 4)) ^ x) * 277803737u;
            return (x ^ (x >> 22)) / (float) uint.MaxValue;
        }
    }

    private void DrawFlightSmoke(DrawingHandleWorld h, Vector2 impact, float heading, SWStarshipCrashShipPrototype variant, int seed, float age)
    {
        var direction = new Vector2(MathF.Cos(heading), MathF.Sin(heading));
        var side = new Vector2(-direction.Y, direction.X);
        // Fixed emissions reconstruct the past world trajectory for late arrivals.
        for (var i = 49; i >= 0; i--)
        {
            var emitted = -FlightDuration + i * 0.11f;
            var life = age - emitted;
            if (life < 0f || life > 3.8f) continue;
            FlightPose(impact, heading, seed, emitted, out var ship, out var angle, out _);
            var nose = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var lateral = new Vector2(-nose.Y, nose.X);
            var cloud = ship - nose * NozzleX(variant) + lateral * NozzleY(variant)
                - direction * (life * 0.8f) + side * ((Noise(i, seed) - 0.5f) * life * 0.65f) + new Vector2(0f, life * 0.25f);
            var fade = Math.Clamp(life * 4f, 0f, 1f) * (1f - life / 3.8f);
            var size = 0.35f + life * 0.38f;
            DrawSmoke(h, cloud, size * 2.8f, i, Color.FromHex("#282528").WithAlpha(fade * 0.58f));
            DrawSmoke(h, cloud + side * size * 0.44f, size * 1.8f, i + 2, Color.FromHex("#48413e").WithAlpha(fade * 0.3f));
            if (life < 1.3f)
            {
                var wingCloud = ship + lateral * 2.2f - direction * life * 1.2f + side * ((Noise(i + 300, seed) - 0.5f) * life);
                DrawSmoke(h, wingCloud, 1.1f + life * 1.8f, i + 4, Color.FromHex("#292426").WithAlpha((1f - life / 1.3f) * 0.5f));
            }
        }
    }

    private static float NozzleX(SWStarshipCrashShipPrototype ship) => (ship.FrameSize.X * 0.5f - ship.NozzleX) / EyeManager.PixelsPerMeter;
    private static float NozzleY(SWStarshipCrashShipPrototype ship) => ship.NozzleY / EyeManager.PixelsPerMeter;

    private void DrawEngineSparks(DrawingHandleWorld h, Vector2 ship, float angle, SWStarshipCrashShipPrototype variant, int seed, float age)
    {
        var nose = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        var side = new Vector2(-nose.Y, nose.X);
        var damaged = ship - nose * NozzleX(variant) + side * NozzleY(variant);
        DrawFlare(h, damaged, 2.1f, ((age + FlightDuration) % 0.8f) / 0.8f, 0.65f);
        for (var i = 0; i < 10; i++)
        {
            var phase = (age + FlightDuration + i * 0.071f + (seed & 15) * 0.01f) % 0.7f;
            var engine = ship - nose * NozzleX(variant) + side * (NozzleY(variant) * (i % 2 == 0 ? 1f : -1f));
            var p = engine - nose * (phase * 4f) + side * ((Noise(i, seed) - 0.5f) * phase * 1.6f);
            h.DrawLine(p, p - nose * (0.15f + phase * 0.45f), Color.FromHex("#ffb55d").WithAlpha((1f - phase / 0.7f) * 0.85f));
        }
    }

    private void DrawWingDamage(DrawingHandleWorld h, Vector2 ship, float angle, float age, int seed)
    {
        var forward = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        var side = new Vector2(-forward.Y, forward.X);
        var damage = ship + side * 2.2f;
        DrawFlare(h, damage, 2.2f, 0.45f + ((age + FlightDuration) % 0.7f) * 0.5f, 0.9f);
        for (var i = 0; i < 7; i++)
        {
            var phase = (age + FlightDuration + i * 0.1f) % 0.75f;
            var p = damage - forward * (phase * 3f) + side * ((Noise(i + 320, seed) - 0.5f) * phase);
            h.DrawLine(p, p - forward * (0.25f + phase * 0.6f), Color.FromHex("#ffc17b").WithAlpha(1f - phase / 0.75f));
        }
    }

    private void DrawShip(DrawingHandleWorld h, Vector2 p, float angle, SWStarshipCrashShipPrototype variant, Color tint)
    {
        if (!_resources.TryGetResource<TextureResource>(variant.Texture, out var resource))
            return;
        var transports = resource.Texture;
        var size = variant.FrameSize;
        var top = variant.CropTop;
        if (size.X <= 0 || size.Y <= 0 || !float.IsFinite(top) || top < 0f ||
            size.X > transports.Width || top + size.Y > transports.Height)
            return;
        var region = new UIBox2(0f, top, size.X, top + size.Y);
        h.SetTransform(Matrix3x2.CreateRotation(angle) * Matrix3x2.CreateTranslation(p));
        h.DrawTextureRectRegion(transports, Box2.CenteredAround(Vector2.Zero, new Vector2(size.X, size.Y) / EyeManager.PixelsPerMeter), tint, region);
        h.SetTransform(Matrix3x2.Identity);
    }

    private void DrawGroundScrape(DrawingHandleWorld h, Vector2 impact, float heading, int seed, float age)
    {
        if (age < -0.65f || age > 1f) return;
        var forward = new Vector2(MathF.Cos(heading), MathF.Sin(heading));
        var side = new Vector2(-forward.Y, forward.X);
        for (var i = 0; i < 8; i++)
        {
            var emitted = -0.65f + i * 0.08f;
            var life = age - emitted;
            if (life < 0f || life > 1f) continue;
            FlightPose(impact, heading, seed, emitted, out var ship, out var angle, out _);
            var wingSide = new Vector2(-MathF.Sin(angle), MathF.Cos(angle));
            var point = ship + wingSide * 3.2f - forward * life * 1.5f;
            DrawSmoke(h, point + side * life * 0.3f, 1f + life * 2f, i, Color.FromHex("#7d6b59").WithAlpha((1f - life) * 0.35f));
            h.DrawLine(point, point - forward * (0.4f + life), Color.FromHex("#ffc475").WithAlpha(1f - life));
        }
    }

    private void DrawFragments(DrawingHandleWorld h, Vector2 impact, Vector2 forward, Vector2 side, float heading, float age, int seed)
    {
        if (_scrapPanel == null)
        {
            var rsi = _resources.GetResource<RSIResource>(new ResPath("/Textures/Objects/Materials/Scrap/generic.rsi")).RSI;
            if (!rsi.TryGetState("junk-airlock-2", out var panel) ||
                !rsi.TryGetState("junk-firelock-2", out var bent) ||
                !rsi.TryGetState("tube", out var tube))
                throw new InvalidOperationException("Missing crash scrap RSI states");
            _scrapPanel = panel.GetFrames(RsiDirection.South)[0];
            _scrapBent = bent.GetFrames(RsiDirection.South)[0];
            _scrapTube = tube.GetFrames(RsiDirection.South)[0];
        }
        if (!_fragmentsLoaded)
        {
            _fragmentsLoaded = true;
            if (_resources.TryGetResource<TextureResource>(new ResPath("/Textures/_SW/Effects/StarshipCrash/fragments.png"), out var fragments) &&
                fragments.Texture.Height > 0 && fragments.Texture.Width == 3 * fragments.Texture.Height)
                _fragments = fragments.Texture;
        }
        for (var i = 0; i < 16; i++)
        {
            var x = (Noise(i + 10, seed) - 0.5f) * 12f;
            var y = (Noise(i + 40, seed) - 0.5f) * 4f;
            var start = impact + forward * x + side * y;
            var speed = 9f + Noise(i + 70, seed) * 8f;
            var spread = (Noise(i + 100, seed) * 2f - 1f) * 7f;
            var travel = (1f - MathF.Exp(-age * 0.7f)) / 0.7f;
            var ground = start + (forward * speed + side * spread) * travel;
            var flight = 0.65f + Noise(i + 130, seed) * 0.85f;
            var lift = 1.5f + Noise(i + 160, seed) * 3f;
            var bounce = age < flight ? lift * age * (flight - age)
                : age < flight + 0.38f ? lift * 0.3f * (age - flight) * (flight + 0.38f - age) : 0f;
            var fade = Math.Clamp((3.1f - age) / 0.8f, 0f, 1f);
            if (fade <= 0f) continue;
            var pos = ground + new Vector2(0f, bounce);
            var texture = (i % 3 == 0 ? _scrapPanel : i % 3 == 1 ? _scrapBent : _scrapTube)!;
            UIBox2? region = null;
            var width = texture.Width;
            var height = texture.Height;
            if (i < 3 && _fragments != null)
            {
                texture = _fragments;
                width = height = texture.Height;
                region = new UIBox2(i * width, 0, (i + 1) * width, height);
            }
            var nativeSize = new Vector2(width, height) / EyeManager.PixelsPerMeter;
            h.DrawCircle(ground, nativeSize.X * 0.22f, Color.Black.WithAlpha(fade * 0.18f));
            var spin = (Noise(i + 220, seed) * 2f - 1f) * 5f;
            var angle = heading + Noise(i + 250, seed) * MathF.Tau + spin * Math.Min(age, flight + 0.38f);
            h.SetTransform(Matrix3x2.CreateRotation(angle) * Matrix3x2.CreateTranslation(pos));
            h.DrawTextureRectRegion(texture, Box2.CenteredAround(Vector2.Zero, nativeSize), Color.White.WithAlpha(fade), region);
            h.SetTransform(Matrix3x2.Identity);
            if (age < 1.8f)
            {
                var spark = pos - forward * 0.2f;
                h.DrawLine(spark, spark - forward * (0.25f + Noise(i + 280, seed) * 0.5f) - side * spread * 0.04f,
                    Color.FromHex("#ffc17b").WithAlpha(fade * (1f - age / 1.8f)));
            }
        }
    }

    private void DrawSmoke(DrawingHandleWorld h, Vector2 pos, float size, int index, Color tint)
    {
        _burst ??= _resources.GetTexture(new ResPath("/Textures/_SW/Effects/Orbital/burst.png"));
        // Late frames have irregular silhouettes and no circular flash.
        var frame = 15 + index % 9;
        var x = frame % 5 * 384;
        var y = frame / 5 * 384;
        h.DrawTextureRectRegion(_burst, Box2.CenteredAround(pos, new Vector2(size, size)), tint,
            new UIBox2(x + 0.5f, y + 0.5f, x + 383.5f, y + 383.5f));
    }

    private void DrawFlare(DrawingHandleWorld h, Vector2 pos, float size, float phase, float opacity)
    {
        _burst ??= _resources.GetTexture(new ResPath("/Textures/_SW/Effects/Orbital/burst.png"));
        var frame = Math.Clamp((int) (phase * 25f), 0, 24);
        var x = frame % 5 * 384;
        var y = frame / 5 * 384;
        h.DrawTextureRectRegion(_burst, Box2.CenteredAround(pos, new Vector2(size, size)), Color.White.WithAlpha(opacity), new UIBox2(x + 0.5f, y + 0.5f, x + 383.5f, y + 383.5f));
    }

    private void DrawImpact(DrawingHandleWorld h, Vector2 impact, Vector2 forward, Vector2 side, float age, int seed)
    {
        for (var i = 0; i < 9; i++)
        {
            var t = age - (i % 5) * 0.14f;
            if (t < 0f) continue;
            var slide = Math.Min(age, 0.5f);
            var x = ((i % 5) - 2) * 2.4f + 7.2f * (slide - slide * slide);
            var lateral = (Noise(i + 100, seed) - 0.5f) * 3.2f;
            if (t < 1.4f)
                DrawFlare(h, impact + forward * x + side * lateral, 2.8f + Noise(i + 120, seed) * 3.5f + t * 1.1f, t / 1.4f, Math.Clamp((1.4f - t) * 2f, 0f, 1f));
        }
        if (age < 1.4f)
            DrawFlare(h, impact + forward * (7.2f * (Math.Min(age, 0.5f) - Math.Min(age, 0.5f) * Math.Min(age, 0.5f))),
                9f + age * 2f, age / 1.4f, Math.Clamp((1.4f - age) * 2f, 0f, 1f));
        if (age < 0.24f)
            DrawFlare(h, impact, 6f + age * 4f, 0.6f, (1f - age / 0.24f) * 0.95f);
        for (var i = 0; i < 25; i++)
        {
            var t = age - (i % 5) * 0.1f;
            if (t < 0f || t > 7f) continue;
            var lateral = Noise(i + 140, seed) * 2f - 1f;
            var cloud = impact + forward * (-3f + Noise(i + 150, seed) * 5f + t * (0.6f + Noise(i + 160, seed)))
                + side * lateral * (0.6f + t * 0.55f) + new Vector2(0f, t * 0.15f);
            var fade = Math.Clamp(t * 3f, 0f, 1f) * (1f - t / 7f);
            var radius = 0.35f + t * 0.19f + Noise(i + 170, seed) * 0.35f;
            DrawSmoke(h, cloud, radius * 2.5f, i, Color.FromHex(i % 3 == 0 ? "#75665b" : "#393536").WithAlpha(fade * 0.25f));
            if (t < 1.6f)
            {
                var spark = impact + forward * (t * (4f + Noise(i + 180, seed) * 5f)) + side * lateral * t * 5f;
                h.DrawLine(spark, spark - forward * 0.45f, Color.FromHex("#ffc17b").WithAlpha((1f - t / 1.6f) * 0.8f));
            }
        }
    }
}

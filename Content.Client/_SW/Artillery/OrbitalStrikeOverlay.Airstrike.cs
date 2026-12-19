using System.Numerics;
using Content.Shared._SW.Artillery;
using Content.Client.Resources;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.Client._SW.Artillery;

public sealed partial class OrbitalStrikeOverlay
{
    private static readonly (float Side, float Front, float Rear)[] Sections =
    {
        (0f, 3.2f, -2.35f), (0.45f, 3.1f, -2.45f), (0.8f, 2.65f, -2.4f),
        (1.05f, 1.6f, -1.65f), (1.25f, 1.35f, -1.6f), (1.5f, 2.25f, -3.1f),
        (2.05f, 2.3f, -3.2f), (2.3f, 1.7f, -2.6f), (2.5f, 0.4f, -1.55f),
        (2.8f, 0.1f, -1.5f), (3.15f, 0.8f, -1.8f), (4.1f, 1.3f, -1.85f),
        (4.55f, 2.1f, -1.4f), (4.7f, 2.35f, -0.75f),
    };
    private readonly Vector2[] _triangles = new Vector2[(Sections.Length - 1) * 12];

    private void DrawAirstrikes(in OverlayDrawArgs args)
    {
        var query = _entities.EntityQueryEnumerator<SWAirstrikeComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var strike, out var x))
        {
            if (!strike.Active || x.MapID != args.MapId || x.GridUid is not { } grid)
                continue;
            var t = (float) (_timing.CurTime - strike.StartedAt - _entities.System<MetaDataSystem>().GetPauseTime(uid)).TotalSeconds;
            var origin = _transform.GetWorldPosition(x);
            if (t < 0 || t > (strike.SignalFlare ? SWAirstrikeComponent.CenterTime + SWAirstrikeComponent.FlareDescent + SWAirstrikeComponent.FlareDuration : 10f) || !args.WorldBounds.Enlarged(100).Contains(origin))
                continue;
            var rotation = _transform.GetWorldRotation(grid);
            var forward = rotation.RotateVec(strike.Course);
            var side = new Vector2(-forward.Y, forward.X);
            for (var ship = 0; ship < (strike.SignalFlare ? 1 : 3); ship++)
            {
                var lag = ship == 0 ? 0f : SWAirstrikeComponent.WingLag;
                var lateral = ship == 0 ? 0f : (ship == 1 ? -SWAirstrikeComponent.WingOffset : SWAirstrikeComponent.WingOffset);
                var distance = (t - SWAirstrikeComponent.CenterTime - lag) * SWAirstrikeComponent.Speed;
                var entrance = Math.Clamp((distance + 36f) / 20f, 0f, 1f);
                var departure = Math.Clamp((distance - 12f) / 22f, 0f, 1f);
                entrance = entrance * entrance * (3f - 2f * entrance);
                var fade = departure * departure * (3f - 2f * departure);
                var opacity = entrance * (1f - fade);
                var pos = origin + forward * distance + side * lateral;
                if (opacity > 0f && args.WorldBounds.Enlarged(10).Contains(pos))
                    DrawShip(args.WorldHandle, pos, forward, side, opacity, fade);
            }
            if (strike.SignalFlare)
            {
                if (t >= SWAirstrikeComponent.CenterTime)
                    DrawSignalFlare(args.WorldHandle, origin, (-(args.Viewport.Eye?.Rotation ?? Angle.Zero)).RotateVec(Vector2.UnitY), t - SWAirstrikeComponent.CenterTime);
                continue;
            }
            _burst ??= _resources.GetTexture(new ResPath("/Textures/_SW/Effects/Orbital/burst.png"));
            for (var i = 0; i < strike.Impacts.Length && i < strike.ImpactTimes.Length && i < 64; i++)
            {
                var age = t - strike.ImpactTimes[i];
                if (age < 0 || age >= 2.5f || (strike.Fired & (1UL << i)) == 0)
                    continue;
                var target = origin + rotation.RotateVec(strike.Impacts[i]);
                if (!args.WorldBounds.Enlarged(8).Contains(target))
                    continue;
                if (age < 1.35f)
                    DrawBurst(args.WorldHandle, _burst, target, age, i, false);
                DrawImpact(args.WorldHandle, target, age, i, false);
            }
        }
    }
    private void DrawShip(DrawingHandleWorld handle, Vector2 position, Vector2 forward, Vector2 side, float opacity, float departure)
    {
        // Adjacent strips share their edges, so a translucent silhouette has no dark seams.
        for (var layer = 2; layer >= 0; layer--)
        {
            var scale = 1f - 0.2f * departure + layer * (0.12f + departure * 0.12f);
            var count = 0;
            for (var i = 0; i < Sections.Length - 1; i++)
            {
                var inner = Sections[i];
                var outer = Sections[i + 1];
                for (var half = -1; half <= 1; half += 2)
                {
                    var innerFront = position + (forward * inner.Front + side * (half * inner.Side)) * scale;
                    var innerRear = position + (forward * inner.Rear + side * (half * inner.Side)) * scale;
                    var outerFront = position + (forward * outer.Front + side * (half * outer.Side)) * scale;
                    var outerRear = position + (forward * outer.Rear + side * (half * outer.Side)) * scale;
                    if (half < 0)
                    {
                        _triangles[count++] = innerFront;
                        _triangles[count++] = outerFront;
                        _triangles[count++] = innerRear;
                        _triangles[count++] = innerRear;
                        _triangles[count++] = outerFront;
                        _triangles[count++] = outerRear;
                    }
                    else
                    {
                        _triangles[count++] = innerFront;
                        _triangles[count++] = innerRear;
                        _triangles[count++] = outerFront;
                        _triangles[count++] = innerRear;
                        _triangles[count++] = outerRear;
                        _triangles[count++] = outerFront;
                    }
                }
            }
            var alpha = layer == 0 ? 0.34f : 0.045f;
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _triangles.AsSpan(0, count), Color.Black.WithAlpha(alpha * opacity));
        }
    }
}

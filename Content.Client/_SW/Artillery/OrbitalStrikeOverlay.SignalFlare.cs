using System;
using System.Numerics;
using Content.Client.Resources;
using Content.Shared._SW.Artillery;
using Robust.Client.Graphics;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.Client._SW.Artillery;

public sealed partial class OrbitalStrikeOverlay
{
    private static readonly Color FlareRed = Color.FromHex("#ed2738");
    private static readonly Color FlarePale = Color.FromHex("#f9ded0");
    private static readonly Color FlareDark = Color.FromHex("#391a20");
    private Texture? _flareCanopy;
    private Texture? _flareSmoke0;
    private Texture? _flareSmoke1;
    private Texture? _flareSmoke2;
    private Texture? _flareSmoke3;

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0f, 1f);
        return value * value * (3f - 2f * value);
    }

    private static void FlareTexture(DrawingHandleWorld handle, Texture texture, Vector2 center, Vector2 size, float angle, float alpha)
    {
        handle.SetTransform(Matrix3x2.CreateRotation(angle) * Matrix3x2.CreateTranslation(center));
        handle.DrawTextureRect(texture, Box2.CenteredAround(Vector2.Zero, size), Color.White.WithAlpha(alpha));
        handle.SetTransform(Matrix3x2.Identity);
    }

    private void DrawSignalFlare(DrawingHandleWorld handle, Vector2 origin, Vector2 up, float age)
    {
        if (age < 0f || age >= SWAirstrikeComponent.FlareDescent + SWAirstrikeComponent.FlareDuration)
            return;

        _flareCanopy ??= _resources.GetTexture(new ResPath("/Textures/_SW/Effects/SignalFlare/canopy.png"));
        var right = new Vector2(up.Y, -up.X);
        var angle = MathF.Atan2(right.Y, right.X);
        var descent = SWAirstrikeComponent.FlareDescent;
        var progress = Math.Clamp(age / descent, 0f, 1f);
        var opening = Smooth((age - 0.22f) / 0.7f);
        var settling = Smooth((age - descent) / 1.1f);
        var height = 4.5f * (1f - progress) * (1f - progress);
        var sway = MathF.Sin(age * 2.4f) * 0.16f * opening * (1f - progress);
        var load = origin + up * height + right * sway;
        handle.DrawCircle(origin, 0.12f + progress * 0.12f, Color.Black.WithAlpha(0.13f + progress * 0.13f));

        if (age < descent + 1.1f)
        {
            var width = (0.25f + 1.95f * opening) * (1f - 0.28f * settling);
            var canopy = load + up * (0.9f * opening * (1f - settling)) + right * (0.12f * MathF.Sin(age * 2f) * opening + 0.5f * settling);
            var alpha = opening * (1f - Smooth((settling - 0.65f) / 0.35f));
            if (alpha > 0f)
            {
                var lineColor = FlarePale.WithAlpha(alpha * 0.72f);
                for (var i = -2; i <= 2; i++)
                {
                    var start = canopy + right * (width * i * 0.18f);
                    handle.DrawLine(start, load + right * (i < 0 ? -0.07f : 0.07f), lineColor);
                }
                FlareTexture(handle, _flareCanopy, canopy + up * (0.28f * (1f - settling)),
                    new Vector2(width, (0.2f + 1.08f * opening) * (1f - 0.77f * settling)), angle, alpha);
            }
            Beam(handle, load - up * 0.12f, load + up * 0.12f, 0.075f, 0.075f, FlareDark);
            Beam(handle, load + up * 0.04f, load + up * 0.075f, 0.077f, 0.077f, FlareRed);
            handle.DrawLine(load - up * 0.08f - right * 0.035f, load + up * 0.08f - right * 0.035f, FlarePale.WithAlpha(0.35f));
        }

        if (age < descent)
            return;
        _flareSmoke0 ??= _resources.GetTexture(new ResPath("/Textures/_SW/Effects/SignalFlare/smoke0.png"));
        _flareSmoke1 ??= _resources.GetTexture(new ResPath("/Textures/_SW/Effects/SignalFlare/smoke1.png"));
        _flareSmoke2 ??= _resources.GetTexture(new ResPath("/Textures/_SW/Effects/SignalFlare/smoke2.png"));
        _flareSmoke3 ??= _resources.GetTexture(new ResPath("/Textures/_SW/Effects/SignalFlare/smoke3.png"));
        var burn = age - descent;
        var strength = Smooth(burn / 0.8f) * Smooth((SWAirstrikeComponent.FlareDuration - burn) / 8f);
        // Independent, evenly spaced parcels rise continuously, each with a distinct silhouette.
        for (var i = 23; i >= 0; i--)
        {
            var travel = (burn * 0.19f + i / 24f) % 1f;
            var y = travel * 6f;
            if (y > burn * 1.14f)
                continue;
            var drift = 0.15f * y + MathF.Sin(travel * 7f + i * 2.13f + burn * 0.22f) * (0.06f + travel * 0.25f);
            var center = origin + up * (0.15f + y) + right * drift;
            var alpha = strength * Smooth((burn * 1.14f - y) * 2f) * Smooth((1f - travel) * 3f) * Smooth(travel * 12f) * 0.52f;
            var size = 0.65f + travel * 2.7f;
            var texture = (i % 4) switch { 0 => _flareSmoke0, 1 => _flareSmoke1, 2 => _flareSmoke2, _ => _flareSmoke3 };
            FlareTexture(handle, texture, center, new Vector2(size, size), angle + MathF.Sin(i * 3f + burn * 0.2f) * 0.15f, alpha);
        }
        // A closely overlapped, narrow plume joins the source to the drifting upper smoke.
        for (var i = 7; i >= 0; i--)
        {
            var y = 0.08f + i * 0.19f;
            var rise = Smooth((burn * 1.14f - y) * 2f);
            var wobble = MathF.Sin(burn * 0.7f + i * 0.7f) * 0.035f;
            var center = origin + up * y + right * (0.10f * y + wobble);
            var size = 0.6f + y * 0.25f;
            var texture = (i % 4) switch { 0 => _flareSmoke0, 1 => _flareSmoke1, 2 => _flareSmoke2, _ => _flareSmoke3 };
            FlareTexture(handle, texture, center, new Vector2(size, size * 1.3f), angle, strength * rise * 0.7f);
        }
        var pulse = 0.8f + 0.2f * MathF.Sin(burn * 11f);
        handle.DrawCircle(origin, 0.14f, FlareRed.WithAlpha(strength * pulse * 0.34f));
        handle.DrawCircle(origin, 0.065f, FlareRed.WithAlpha(strength * pulse));
        handle.DrawCircle(origin, 0.027f, FlarePale.WithAlpha(strength));
        for (var i = 0; i < 5; i++)
        {
            var phase = (burn * 1.5f + i * 0.21f) % 1f;
            var spark = origin + up * (0.08f + phase * 0.38f) + right * (MathF.Sin(i * 8f + burn * 3f) * phase * 0.24f);
            handle.DrawCircle(spark, 0.018f * (1f - phase), FlarePale.WithAlpha(strength * (1f - phase)));
        }
    }
}

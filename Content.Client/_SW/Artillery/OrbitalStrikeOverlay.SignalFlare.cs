using System;
using System.Numerics;
using Content.Shared._SW.Artillery;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Maths;

namespace Content.Client._SW.Artillery;

public sealed partial class OrbitalStrikeOverlay
{
    private static readonly Color FlareRed = Color.FromHex("#ed2738");
    private static readonly Color FlarePale = Color.FromHex("#f9ded0");
    private static readonly Color FlareSmoke = Color.FromHex("#bc2434");
    private static readonly Color FlareDark = Color.FromHex("#541522");

    private void DrawSignalFlare(DrawingHandleWorld handle, Vector2 origin, Vector2 up, float age)
    {
        if (age < 0f || age >= SWAirstrikeComponent.FlareDescent + SWAirstrikeComponent.FlareDuration)
            return;

        var right = new Vector2(up.Y, -up.X);
        var descent = SWAirstrikeComponent.FlareDescent;
        var progress = Math.Clamp(age / descent, 0f, 1f);
        var height = 4.5f * (1f - progress) * (1f - progress);
        var sway = MathF.Sin(age * 2.4f) * 0.18f * (1f - progress);
        var load = origin + up * height + right * sway;
        var shadow = 0.12f + progress * 0.12f;
        handle.DrawCircle(origin, shadow, Color.Black.WithAlpha(0.13f + progress * 0.13f));

        // The small package leaves the aircraft before the canopy opens.
        if (age < descent + 1.1f)
        {
            var opening = Math.Clamp((age - 0.3f) / 0.55f, 0f, 1f);
            var settling = Math.Clamp((age - descent) / 1.1f, 0f, 1f);
            var canopyAlpha = opening * (1f - settling);
            var canopyHeight = 1.05f * opening * (1f - settling * 0.85f);
            var canopy = load + up * canopyHeight + right * (0.12f * MathF.Sin(age * 2f));
            var width = 0.8f * opening * (1f - settling * 0.25f);
            if (canopyAlpha > 0f)
            {
                // Each panel follows an arched upper edge and a scalloped skirt.
                for (var i = 0; i < 8; i++)
                {
                    var x0 = -1f + i / 4f;
                    var x1 = -1f + (i + 1) / 4f;
                    var xm = (x0 + x1) * 0.5f;
                    var dome = 0.55f * opening * (1f - settling * 0.8f);
                    var bottom0 = canopy + right * (width * x0);
                    var bottom1 = canopy + right * (width * x1);
                    var bottomMid = canopy + right * (width * xm) - up * (0.055f * opening);
                    var top0 = bottom0 + up * (dome * MathF.Sqrt(MathF.Max(0f, 1f - x0 * x0)));
                    var top1 = bottom1 + up * (dome * MathF.Sqrt(MathF.Max(0f, 1f - x1 * x1)));
                    var topMid = canopy + right * (width * xm) + up * (dome * MathF.Sqrt(MathF.Max(0f, 1f - xm * xm)));
                    var v = _vertices.AsSpan(0, 12);
                    v[0] = bottom0; v[1] = bottomMid; v[2] = topMid;
                    v[3] = bottom0; v[4] = topMid; v[5] = top0;
                    v[6] = bottomMid; v[7] = bottom1; v[8] = top1;
                    v[9] = bottomMid; v[10] = top1; v[11] = topMid;
                    handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, v,
                        (i % 2 == 0 ? FlareRed : FlarePale).WithAlpha(canopyAlpha * 0.92f));
                    if (i % 2 == 0)
                        handle.DrawLine(bottom0, load, FlarePale.WithAlpha(canopyAlpha * 0.75f));
                }
                handle.DrawLine(canopy + right * width, load, FlarePale.WithAlpha(canopyAlpha * 0.75f));
            }
            Beam(handle, load - up * 0.11f, load + up * 0.11f, 0.09f, 0.09f, FlareDark);
            handle.DrawCircle(load, 0.055f, FlarePale);
        }

        if (age < descent)
            return;
        var burn = age - descent;
        var fade = Math.Clamp((SWAirstrikeComponent.FlareDuration - burn) / 8f, 0f, 1f);
        var appear = Math.Clamp(burn / 0.8f, 0f, 1f);
        var strength = fade * appear;
        // Fixed-phase wisps fill from the ground on ignition, then circulate continuously.
        for (var i = 0; i < 20; i++)
        {
            var phase = (burn * 0.17f + i / 20f) % 1f;
            var y = phase * 6f;
            if (y > burn)
                continue;
            var drift = 0.13f * y + MathF.Sin(phase * 9f + i * 2.1f + burn * 0.35f) * (0.1f + phase * 0.36f);
            var center = origin + up * (0.22f + y) + right * drift;
            var edgeFade = Math.Clamp((burn - y) * 1.5f, 0f, 1f);
            var alpha = strength * edgeFade * (1f - phase) * Math.Clamp(phase * 10f + 0.3f, 0f, 1f);
            var radius = 0.22f + phase * 0.44f;
            // Low-opacity outer layers soften the outline while the inner body stays saturated.
            handle.DrawCircle(center, radius * 1.45f, FlareSmoke.WithAlpha(alpha * 0.035f));
            handle.DrawCircle(center + right * (radius * 0.3f), radius * 1.08f, FlareSmoke.WithAlpha(alpha * 0.08f));
            handle.DrawCircle(center, radius * 0.72f, FlareRed.WithAlpha(alpha * 0.13f));
        }
        var pulse = 0.8f + 0.2f * MathF.Sin(burn * 11f);
        for (var i = 3; i >= 1; i--)
            handle.DrawCircle(origin, 0.18f * i, FlareRed.WithAlpha(strength * pulse * 0.11f));
        handle.DrawCircle(origin, 0.11f, FlareRed.WithAlpha(strength * pulse));
        handle.DrawCircle(origin, 0.045f, FlarePale.WithAlpha(strength));
        for (var i = 0; i < 5; i++)
        {
            var phase = (burn * 1.5f + i * 0.21f) % 1f;
            var spark = origin + up * (0.15f + phase * 0.65f) + right * (MathF.Sin(i * 8f + burn * 3f) * phase * 0.3f);
            handle.DrawCircle(spark, 0.025f * (1f - phase), FlarePale.WithAlpha(strength * (1f - phase)));
        }
    }
}

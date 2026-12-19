using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._SW.ForceUsers.Mastery;

/// <summary>Frames the selected technique's own sprite in the colour of the current path.</summary>
public sealed class SWForceMasteryEmblem : Control
{
    public Color Accent { get; set; } = Color.White;

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var center = new Vector2(PixelWidth, PixelHeight) / 2;
        var radius = PixelHeight * 0.39f;

        handle.DrawCircle(center, radius, Accent.WithAlpha(0.09f));
        handle.DrawCircle(center, radius, Accent.WithAlpha(0.55f), false);
        handle.DrawCircle(center, radius + 5 * UIScale, Accent.WithAlpha(0.24f), false);

        for (var sign = -1; sign <= 1; sign += 2)
        {
            var axis = sign * Vector2.UnitX;
            var point = center + axis * (radius + 14 * UIScale);
            var extent = center + axis * (center.X - 5 * UIScale);
            handle.DrawLine(point, extent, Accent.WithAlpha(0.4f));
            var delta = Vector2.UnitY * 4 * UIScale;
            handle.DrawLine(point - delta, point + axis * 4 * UIScale, Accent);
            handle.DrawLine(point + delta, point + axis * 4 * UIScale, Accent);
        }
    }
}

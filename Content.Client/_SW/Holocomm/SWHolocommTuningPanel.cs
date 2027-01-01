using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._SW.Holocomm;

/// <summary>Local confirmation glint drawn underneath the row's controls.</summary>
public sealed class SWHolocommTuningPanel : PanelContainer
{
    private readonly IGameTiming _clock = IoCManager.Resolve<IGameTiming>();
    private double _started = double.NegativeInfinity;
    private bool _network;
    private static readonly Color Amber = Color.FromHex("#F4BA69");
    private static readonly Color Cyan = Color.FromHex("#68E4EB");

    public void Reset() => _started = double.NegativeInfinity;

    public void Confirm(bool network = false)
    {
        _network = network;
        _started = _clock.RealTime.TotalSeconds;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var duration = _network ? 1.0 : 0.65;
        var t = (float) ((_clock.RealTime.TotalSeconds - _started) / duration);
        if (t is < 0 or >= 1) return;
        var width = (float) PixelWidth;
        var height = (float) PixelHeight;
        var fade = (1f - t) * (1f - t);
        var eased = 1f - MathF.Pow(1f - t, 3f);
        var color = _network && t < 0.65f ? Amber : Cyan;
        handle.DrawRect(new UIBox2(0, 0, width, height), color.WithAlpha(0.10f * fade));
        var x = _network ? width * (0.5f - 0.5f * (1f - eased)) : width * eased;
        handle.DrawRect(new UIBox2(Math.Max(0, x - 5 * UIScale), 0, Math.Min(width, x + 5 * UIScale), height), color.WithAlpha(0.24f * fade));
        if (_network)
        {
            var other = width - x;
            handle.DrawRect(new UIBox2(Math.Max(0, other - 4 * UIScale), 0, Math.Min(width, other + 4 * UIScale), height), color.WithAlpha(0.22f * fade));
        }
        handle.DrawLine(new Vector2(0, height - 2 * UIScale), new Vector2(width * eased, height - 2 * UIScale), color.WithAlpha(0.8f * fade));
    }
}

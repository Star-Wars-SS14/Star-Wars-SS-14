using System.Numerics;
using Content.Shared._SW.Holocomm;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Timing;

namespace Content.Client._SW.Holocomm;

public sealed class SWHolocommScope : Control
{
    public int Frequency;
    public SWHolocommCall Call;
    public bool Powered;
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private double _transition = double.NegativeInfinity, _network = double.NegativeInfinity;
    private int _from, _to;
    private readonly Vector2[] _arcVertices = new Vector2[48 * 6];
    private double _revealStarted = double.NegativeInfinity;
    private double _incoming = double.NegativeInfinity;
    public void Incoming() => _incoming = _timing.RealTime.TotalSeconds;
    public void BeginReveal() => _revealStarted = _timing.RealTime.TotalSeconds;
    public void RevealNow() => _revealStarted = double.NegativeInfinity;
    private static readonly Color Cyan = Color.FromHex("#69E9FF"), Amber = Color.FromHex("#FFC170");
    public SWHolocommScope() { MinSize = new Vector2(110, 110); MouseFilter = MouseFilterMode.Ignore; }
    public void Transition(int from, int to) { _from = from; _to = to; _transition = _timing.RealTime.TotalSeconds; }
    public void ConfirmNetwork() => _network = _timing.RealTime.TotalSeconds;
    public void ResetEffects() { _transition = double.NegativeInfinity; _network = double.NegativeInfinity; _incoming = double.NegativeInfinity; }
    protected override void Draw(DrawingHandleScreen h)
    {
        base.Draw(h);
        var center = new Vector2(PixelWidth, PixelHeight) / 2;
        var r = MathF.Min(PixelWidth, PixelHeight) * 0.43f;
        var power = Powered ? 1f : 0.25f;
        var pulse = Call == SWHolocommCall.Incoming ? .75f + .25f * MathF.Sin((float) _timing.RealTime.TotalSeconds * 4f) : 1f;
        power *= pulse;
        var c = Call == SWHolocommCall.Incoming ? Amber : Cyan;
        h.DrawCircle(center, r * .55f, Color.FromHex("#061923").WithAlpha(.82f), true);
        var incoming = (float) ((_timing.RealTime.TotalSeconds - _incoming) / .5);
        if (incoming is >= 0 and < 1)
            h.DrawCircle(center, r * .67f, Amber.WithAlpha(MathF.Sin(incoming * MathF.PI) * .6f), false);
        DrawArc(h, center, r, 1f, c.WithAlpha(.16f * power));
        var t = (float) ((_timing.RealTime.TotalSeconds - _transition) / .72);
        var n = (float) (_timing.RealTime.TotalSeconds - _network);
        if (t is >= 0 and < 1) h.DrawCircle(center, r * (.6f + .4f * t), Cyan.WithAlpha(.55f * (1 - t) * power), false);
        if (n is >= 0 and < 1) h.DrawCircle(center, r * (.6f + .4f * n), Amber.WithAlpha(.7f * (1 - n) * power), false);
        if (Frequency is >= 10000 and <= 99999)
        {
            var value = (float) Frequency;
            if (t is >= 0 and < 1 && _from is >= 10000 and <= 99999 && _to is >= 10000 and <= 99999)
                value = _from + (_to - _from) * (1 - MathF.Pow(1 - t, 3));
            var fraction = (value - 10000) / 89999f;
            var a = (-.78f + fraction * 1.56f) * MathF.PI - MathF.PI / 2;
            var opening = (float) ((_timing.RealTime.TotalSeconds - _revealStarted) / 1.0);
            if (opening is >= 0 and < 1)
            {
                fraction *= 1 - (1 - opening) * (1 - opening);
                a = (-.78f + fraction * 1.56f) * MathF.PI - MathF.PI / 2;
            }
            DrawArc(h, center, r, fraction, c.WithAlpha(.8f * power));
            var v = new Vector2(MathF.Cos(a), MathF.Sin(a));
            h.DrawLine(center + v * (r * .82f), center + v * (r * 1.06f), c.WithAlpha(power));
            h.DrawCircle(center + v * r, MathF.Max(2, r * .035f), c.WithAlpha(power), true);
        }
    }
    private void DrawArc(DrawingHandleScreen h, Vector2 center, float radius, float fraction, Color color)
    {
        var count = 0;
        for (var i = 0; i < 48 && i / 48f < fraction; i++)
        {
            var start = (-.78f + i / 48f * 1.56f) * MathF.PI - MathF.PI / 2;
            var end = (-.78f + MathF.Min((i + 1) / 48f, fraction) * 1.56f) * MathF.PI - MathF.PI / 2;
            var a = new Vector2(MathF.Cos(start), MathF.Sin(start));
            var b = new Vector2(MathF.Cos(end), MathF.Sin(end));
            var inner = radius - 2 * UIScale;
            var outer = radius + 3 * UIScale;
            _arcVertices[count++] = center + a * inner;
            _arcVertices[count++] = center + a * outer;
            _arcVertices[count++] = center + b * outer;
            _arcVertices[count++] = center + a * inner;
            _arcVertices[count++] = center + b * outer;
            _arcVertices[count++] = center + b * inner;
        }
        if (count > 0) h.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _arcVertices.AsSpan(0, count), color);
    }
}

using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._SW.Holocomm;

/// <summary>Local, decorative projection behind the terminal controls.</summary>
public sealed class SWHolocommProjector : Control
{
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private readonly Vector2[] _vertices = new Vector2[96];
    private Control? _content;
    private Control? _incomingBody;
    private SWHolocommScope? _scope;
    private double _started;
    private bool _revealed;
    private bool _collapse;
    private bool _collapseCreated;
    private bool _removalQueued;
    private float _collapseInitial = 1f;
    private double _incoming = double.NegativeInfinity;
    private static readonly Color Cyan = Color.FromHex("#69E9FF");
    private static readonly Color Amber = Color.FromHex("#FFC170");
    private static readonly Color MetalDark = Color.FromHex("#26333C");
    private static readonly Color MetalMid = Color.FromHex("#455963");
    private static readonly Color MetalLight = Color.FromHex("#9AADB0");
    private static readonly Color Glass = Color.FromHex("#092931");

    public SWHolocommProjector() { MouseFilter = MouseFilterMode.Ignore; }

    public void Bind(Control content, SWHolocommScope scope)
    {
        _content = content;
        _scope = scope;
        scope.BeginReveal();
        _started = _timing.RealTime.TotalSeconds;
        if (_revealed) { content.Visible = true; content.Modulate = Color.White; return; }
        content.Visible = false;
    }

    public void RevealNow()
    {
        _revealed = true;
        _scope?.RevealNow();
        if (_incomingBody != null)
        {
            _incomingBody.Visible = true;
            _incomingBody.Modulate = Color.White;
            _incomingBody = null;
        }
        if (_content == null) return;
        _content.Visible = true;
        _content.Modulate = Color.White;
    }

    public void Incoming(Control body)
    {
        var opening = !_revealed;
        RevealNow();
        _incoming = _timing.RealTime.TotalSeconds;
        _scope?.Incoming();
        if (!opening) return;
        _incomingBody = body;
        body.Visible = false;
        body.Modulate = Color.White.WithAlpha(0);
    }
    public void PlayCollapse(Control window)
    {
        if (_collapseCreated || window.Parent == null || window.PixelWidth <= 0 || window.PixelHeight <= 0) return;
        _collapseCreated = true;
        var ghost = new SWHolocommProjector { _collapse = true, _started = _timing.RealTime.TotalSeconds,
            _collapseInitial = Expansion(),
            MinSize = new Vector2(window.PixelWidth, window.PixelHeight) / window.UIScale };
        window.Parent.AddChild(ghost);
        LayoutContainer.SetPosition(ghost, window.Position);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_collapse)
        {
            if (!_removalQueued && _timing.RealTime.TotalSeconds - _started >= .4)
            {
                _removalQueued = true;
                var parent = Parent;
                UserInterfaceManager.DeferAction(() => { if (parent != null && Parent == parent) parent.RemoveChild(this); });
            }
            return;
        }
        if (_incomingBody != null)
        {
            var progress = Math.Clamp((float) ((_timing.RealTime.TotalSeconds - _incoming) / .35), 0f, 1f);
            _incomingBody.Visible = progress > .01f;
            _incomingBody.Modulate = Color.White.WithAlpha(progress);
            if (progress >= 1) _incomingBody = null;
        }
        if (_revealed || _content == null) return;
        var elapsed = _timing.RealTime.TotalSeconds - _started;
        if (elapsed <= .68) return;
        _content.Visible = true;
        _content.Modulate = Color.White.WithAlpha(Math.Clamp((float) ((elapsed - .68) / .32), 0f, 1f));
        if (elapsed >= 1) RevealNow();
    }

    private float Expansion()
    {
        if (_incomingBody != null) return Math.Clamp((float) ((_timing.RealTime.TotalSeconds - _incoming) / .35), 0f, 1f);
        if (_revealed) return 1f;
        var p = Math.Clamp((float) ((_timing.RealTime.TotalSeconds - _started - .12) / .65), 0f, 1f);
        return 1 - (1 - p) * (1 - p);
    }

    protected override void Draw(DrawingHandleScreen h)
    {
        base.Draw(h);
        var w = (float) PixelWidth;
        var height = (float) PixelHeight;
        if (w <= 0 || height <= 0) return;
        var s = UIScale;
        var t = _collapse ? _collapseInitial * (1f - Math.Clamp((float) ((_timing.RealTime.TotalSeconds - _started) / .4), 0f, 1f)) :
            _revealed ? 1f : Math.Clamp((float) (_timing.RealTime.TotalSeconds - _started), 0f, 1f);
        var expand = _collapse ? _collapseInitial * (1f - Math.Clamp((float) ((_timing.RealTime.TotalSeconds - _started) / .4), 0f, 1f)) : Expansion();
        var fade = _collapse ? 1f - Math.Clamp((float) ((_timing.RealTime.TotalSeconds - _started) / .4), 0f, 1f) : 1f;
        var x = w / 2;
        var compact = height / s < 460;
        var bottom = height - (compact ? 43 : 67) * s;
        var top = bottom + (12 * s - bottom) * expand;
        var left = 14 * s;
        var right = w - left;
        var cut = MathF.Max(0, MathF.Min(MathF.Min(15 * s, w * .04f), (bottom - top) / 2));
        var centerY = height - (compact ? 20 : 32) * s;
        var rx = MathF.Min(w * .26f, 123 * s);
        var ry = MathF.Min((compact ? 8 : 13) * s, rx * .25f);
        void Line(Vector2 a, Vector2 b, Color c) => h.DrawLine(a, b, c);
        void Triangle(Vector2 a, Vector2 b, Vector2 c, Color color)
        {
            _vertices[0] = a; _vertices[1] = b; _vertices[2] = c;
            h.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _vertices.AsSpan(0, 3), color);
        }
        void Ellipse(float cy, float erx, float ery, Color color)
        {
            var center = new Vector2(x, cy);
            for (var i = 0; i < 32; i++)
            {
                var a = i * MathF.Tau / 32; var b = (i + 1) * MathF.Tau / 32;
                _vertices[i * 3] = center;
                _vertices[i * 3 + 1] = center + new Vector2(MathF.Cos(a) * erx, MathF.Sin(a) * ery);
                _vertices[i * 3 + 2] = center + new Vector2(MathF.Cos(b) * erx, MathF.Sin(b) * ery);
            }
            h.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _vertices.AsSpan(), color.WithAlpha(color.A * fade));
        }
        var a = new Vector2(left, top + cut); var b = new Vector2(left + cut, top);
        var c = new Vector2(right - cut, top); var d = new Vector2(right, top + cut);
        var e = new Vector2(right, bottom - cut); var f = new Vector2(right - cut, bottom);
        var g = new Vector2(left + cut, bottom); var j = new Vector2(left, bottom - cut);
        if (_incomingBody != null)
        {
            var backdrop = Glass.WithAlpha(.95f);
            Triangle(new Vector2(left, 12*s), new Vector2(right, 12*s), new Vector2(right, bottom), backdrop);
            Triangle(new Vector2(left, 12*s), new Vector2(right, bottom), new Vector2(left, bottom), backdrop);
        }
        var panel = Glass.WithAlpha(.95f * expand);
        Triangle(a,b,c,panel); Triangle(a,c,d,panel); Triangle(a,d,e,panel);
        Triangle(a,e,f,panel); Triangle(a,f,g,panel); Triangle(a,g,j,panel);
        var border = Cyan.WithAlpha(.34f * expand);
        Line(a,b,border); Line(b,c,border); Line(c,d,border); Line(d,e,border);
        Line(e,f,border); Line(f,g,border); Line(g,j,border); Line(j,a,border);
        var travelling = Cyan.WithAlpha(.7f * expand);
        Line(a, b, travelling); Line(c, d, travelling); Line(e, f, travelling); Line(g, j, travelling);
        // The beam is composed of broad translucent triangular facets.
        var emitter = new Vector2(x, centerY - 5*s);
        Triangle(emitter, g, new Vector2(x, bottom), Cyan.WithAlpha(.13f * expand));
        Triangle(emitter, new Vector2(x, bottom), f, Cyan.WithAlpha(.17f * expand));
        Triangle(emitter, new Vector2(left + cut*2, bottom), new Vector2(x, bottom), Cyan.WithAlpha(.07f * expand));
        Line(emitter, new Vector2(x, bottom), Cyan.WithAlpha(.72f * expand));
        Line(emitter, new Vector2(x - rx * .45f, bottom), Cyan.WithAlpha(.32f * expand));
        Line(emitter, new Vector2(x + rx * .45f, bottom), Cyan.WithAlpha(.32f * expand));
        Line(emitter, g, Cyan.WithAlpha(.26f * expand));
        Line(emitter, f, Cyan.WithAlpha(.18f * expand));
        var incoming = (float) ((_timing.RealTime.TotalSeconds - _incoming) / .5);
        if (incoming is >= 0 and < 1)
        {
            var flash = Amber.WithAlpha(MathF.Sin(incoming * MathF.PI) * .85f);
            Line(g, a, flash); Line(f, d, flash);
            h.DrawCircle(emitter, 8*s, flash, true);
        }
        // Layered ellipses give the low-profile emitter a lit upper bevel and a thick face.
        Ellipse(centerY + 9*s, rx, ry, MetalDark);
        Ellipse(centerY + 6*s, rx, ry, MetalMid);
        Ellipse(centerY + 3*s, rx, ry, MetalDark);
        Ellipse(centerY, rx, ry, MetalLight);
        Ellipse(centerY - 1*s, rx - 3*s, MathF.Max(1, ry - 2*s), MetalMid);
        Ellipse(centerY - 2*s, rx - 8*s, MathF.Max(1, ry - 4*s), MetalDark);
        Line(new Vector2(x-rx*.88f,centerY), new Vector2(x-rx*.65f,centerY-3*s), MetalLight.WithAlpha(.6f * fade));
        Line(new Vector2(x+rx*.68f,centerY-2*s), new Vector2(x+rx*.9f,centerY), MetalLight.WithAlpha(.3f * fade));
        Ellipse(centerY - 3*s, rx * .43f, MathF.Max(1, ry * .35f), Cyan.WithAlpha((.15f + .5f * t) * fade));
        Ellipse(centerY - 3*s, rx * .21f, MathF.Max(1, ry * .16f), Cyan.WithAlpha((.55f + .4f * t) * fade));
        for (var i = -7; i <= 7; i++)
        {
            var px = x + i * rx / 9;
            Line(new Vector2(px, centerY + 8*s), new Vector2(px + 1*s, centerY + 12*s), MetalLight.WithAlpha(.48f * fade));
        }
        Line(new Vector2(x-rx*.65f,centerY+4*s),new Vector2(x+rx*.65f,centerY+4*s),Cyan.WithAlpha(.65f*t*fade));
        h.DrawCircle(new Vector2(x + rx*.68f, centerY + 5*s), 1.4f*s, Amber.WithAlpha(fade), true);
    }
}

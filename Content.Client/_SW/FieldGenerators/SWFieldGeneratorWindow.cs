using System.Numerics;
using Content.Client._SW.GlobalWar.UI;
using Content.Client._SW.UserInterface;
using Content.Shared._SW.FieldGenerators;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._SW.FieldGenerators;

public sealed class SWFieldGeneratorWindow : SWTerminalWindow
{
    private static readonly Color Cyan = Color.FromHex("#5DE8F0");
    private static readonly Color Amber = Color.FromHex("#F7B65F");
    private static readonly Color Text = Color.FromHex("#E6F2F1");
    private static readonly Color Muted = Color.FromHex("#9BAFB2");
    private static readonly Color Panel = Color.FromHex("#101D23");
    private static readonly Color Border = Color.FromHex("#37515A");

    private readonly SWFieldScope _scope = new();
    private readonly SWFieldChargeBar _chargeBar = new();
    private readonly Label _type = new();
    private readonly Label _hint = new();
    private readonly Label _status = new();
    private readonly Label _charge = new();
    private readonly Label _current = new();
    private readonly Label _selected = new();
    private readonly Slider _slider = new()
    {
        MinValue = 5, MaxValue = 50, Rounded = true, MinHeight = 24, HorizontalExpand = true,
    };
    private readonly SWGlobalWarConsoleButton _power = new() { MinHeight = 44, HorizontalExpand = true };
    private readonly SWGlobalWarConsoleButton _apply = new() { MinHeight = 38, HorizontalExpand = true };
    private SWFieldGeneratorUiState? _state;
    private int _radius = 15;
    private bool _editing;

    public event Action<bool>? PowerRequested;
    public event Action<int>? RadiusRequested;

    public SWFieldGeneratorWindow()
    {
        Stylesheet = SWGlobalWarConsoleStyle.Sheet();
        Title = Loc.GetString("sw-field-ui-title");
        SetSize = new Vector2(640, 450);
        MinSize = new Vector2(600, 410);
        _type.FontOverride = SWGlobalWarConsoleStyle.Bold(18);
        _hint.FontOverride = SWGlobalWarConsoleStyle.Body;
        _hint.FontColorOverride = Muted;
        _status.FontOverride = SWGlobalWarConsoleStyle.Bold(17);
        _charge.FontOverride = SWGlobalWarConsoleStyle.Bold(27);
        _charge.FontColorOverride = Text;
        _current.FontOverride = SWGlobalWarConsoleStyle.Strong;
        _selected.FontOverride = SWGlobalWarConsoleStyle.Strong;

        var root = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 8 };
        ContentsContainer.AddChild(root);
        var heading = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 2 };
        heading.AddChild(_type);
        heading.AddChild(_hint);
        root.AddChild(heading);

        var body = new BoxContainer { SeparationOverride = 12, HorizontalExpand = true, VerticalExpand = true };
        root.AddChild(body);
        var scopePanel = new PanelContainer
        {
            PanelOverride = SWTerminalStyle.Box(Panel, Border, 1, 7, 7),
            MinSize = new Vector2(250, 230),
            HorizontalExpand = true,
            VerticalExpand = true,
        };
        scopePanel.AddChild(_scope);
        body.AddChild(scopePanel);

        var controls = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 7,
            MinWidth = 250,
            HorizontalExpand = true,
        };
        body.AddChild(controls);
        controls.AddChild(_status);
        controls.AddChild(_charge);
        controls.AddChild(_chargeBar);
        controls.AddChild(_current);
        controls.AddChild(_selected);
        var adjustment = new BoxContainer { SeparationOverride = 6, MinHeight = 30 };
        var minus = new SWGlobalWarConsoleButton { Text = "−", MinWidth = 36 };
        var plus = new SWGlobalWarConsoleButton { Text = "+", MinWidth = 36 };
        minus.SetAppearance(Text);
        plus.SetAppearance(Text);
        minus.OnPressed += _ => SelectRadius(_radius - 1);
        plus.OnPressed += _ => SelectRadius(_radius + 1);
        adjustment.AddChild(minus);
        adjustment.AddChild(_slider);
        adjustment.AddChild(plus);
        controls.AddChild(adjustment);
        _slider.OnValueChanged += slider => SelectRadius((int) slider.Value);
        _apply.Text = Loc.GetString("sw-field-ui-apply");
        _apply.OnPressed += _ => RadiusRequested?.Invoke(_radius);
        controls.AddChild(_apply);
        _power.OnPressed += _ =>
        {
            if (_state is { } state)
                PowerRequested?.Invoke(!state.Enabled);
        };
        controls.AddChild(_power);
        SelectRadius(15, false);
    }

    private void SelectRadius(int radius, bool editing = true)
    {
        _radius = Math.Clamp(radius, 5, 50);
        _editing = editing;
        _slider.SetValueWithoutEvent(_radius);
        _selected.Text = Loc.GetString("sw-field-ui-selected", ("radius", _radius));
        _scope.Selected = _radius;
        _apply.Disabled = _state == null || _state.Radius == _radius;
    }

    public void UpdateState(SWFieldGeneratorUiState state)
    {
        var first = _state == null;
        _state = state;
        var accent = state.Particle ? Amber : Cyan;
        _type.Text = Loc.GetString(state.Particle ? "sw-field-ui-particle" : "sw-field-ui-ray");
        _type.FontColorOverride = accent;
        _hint.Text = Loc.GetString(state.Particle ? "sw-field-ui-particle-hint" : "sw-field-ui-ray-hint");
        var status = !state.Enabled ? "off" : state.Active ? "active" : state.Depleted ? "depleted" : "waiting";
        _status.Text = Loc.GetString("sw-field-ui-status-" + status);
        _status.FontColorOverride = state.Active ? accent : Muted;
        _charge.Text = Loc.GetString("sw-field-ui-charge", ("charge", state.Charge));
        _current.Text = Loc.GetString("sw-field-ui-current", ("radius", MathF.Round(state.CurrentRadius, 1)));
        _current.FontColorOverride = Muted;
        _selected.FontColorOverride = accent;
        _scope.Particle = state.Particle;
        _scope.Active = state.Active;
        _scope.Radius = state.CurrentRadius;
        _scope.Target = state.Radius;
        _chargeBar.Particle = state.Particle;
        _chargeBar.Charge = state.Charge;
        if (first || !_editing || _radius == state.Radius)
            SelectRadius(state.Radius, false);
        else
            _apply.Disabled = false;
        _power.Text = Loc.GetString(state.Enabled ? "sw-field-ui-power-off" : "sw-field-ui-power-on");
        _power.Accent = state.Particle ? "Mandalorian" : "Season";
        _power.SetAppearance(accent, primary: true);
        _apply.SetAppearance(accent);
    }
}

/// <summary>Local display of actual and proposed radius, not an interactive world map.</summary>
public sealed class SWFieldScope : Control
{
    public bool Particle;
    public bool Active;
    public float Radius = 15;
    public int Target = 15;
    public int Selected = 15;
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private static readonly Color Cyan = Color.FromHex("#5DE8F0");
    private static readonly Color Amber = Color.FromHex("#F7B65F");

    public SWFieldScope()
    {
        MinSize = new Vector2(220, 210);
        RectClipContent = true;
    }

    private static void DrawDashedRadius(DrawingHandleScreen h, Vector2 mid, float scale, Color ink, int radius)
    {
        var desired = (22f + radius / 50f * 60f) * scale;
        for (var i = 0; i < 48; i += 2)
        {
            var a = MathF.Tau * i / 48f;
            var b = MathF.Tau * (i + 1) / 48f;
            h.DrawLine(mid + new Vector2(MathF.Cos(a), MathF.Sin(a)) * desired,
                mid + new Vector2(MathF.Cos(b), MathF.Sin(b)) * desired, ink.WithAlpha(0.65f));
        }
    }
    protected override void Draw(DrawingHandleScreen h)
    {
        base.Draw(h);
        var size = new Vector2(PixelWidth, PixelHeight);
        var mid = size / 2;
        var scale = Math.Min(size.X, size.Y) / 220f;
        var ink = Particle ? Amber : Cyan;
        h.DrawRect(new UIBox2(Vector2.Zero, size), Color.FromHex("#07161C"));
        var grid = 18 * scale;
        for (var x = mid.X % grid; x < size.X; x += grid)
            h.DrawLine(new Vector2(x, 0), new Vector2(x, size.Y), ink.WithAlpha(0.08f));
        for (var y = mid.Y % grid; y < size.Y; y += grid)
            h.DrawLine(new Vector2(0, y), new Vector2(size.X, y), ink.WithAlpha(0.08f));
        var outer = 88 * scale;
        h.DrawCircle(mid, outer, ink.WithAlpha(0.14f), false);
        h.DrawCircle(mid, outer * 0.5f, ink.WithAlpha(0.12f), false);
        h.DrawLine(mid - new Vector2(outer, 0), mid + new Vector2(outer, 0), ink.WithAlpha(0.16f));
        h.DrawLine(mid - new Vector2(0, outer), mid + new Vector2(0, outer), ink.WithAlpha(0.16f));
        var actual = (22f + Radius / 50f * 60f) * scale;
        h.DrawCircle(mid, actual, ink.WithAlpha(Active ? 0.85f : 0.23f), false);
        if (Target != Radius && Target != Selected)
            DrawDashedRadius(h, mid, scale, ink, Target);
        if (Selected != Radius)
        {
            var desired = (22f + Selected / 50f * 60f) * scale;
            for (var i = 0; i < 48; i += 2)
            {
                var a = MathF.Tau * i / 48f;
                var b = MathF.Tau * (i + 1) / 48f;
                h.DrawLine(mid + new Vector2(MathF.Cos(a), MathF.Sin(a)) * desired,
                    mid + new Vector2(MathF.Cos(b), MathF.Sin(b)) * desired, ink.WithAlpha(0.95f));
            }
        }
        for (var i = 0; i < 24; i++)
        {
            var angle = MathF.Tau * i / 24;
            var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            h.DrawLine(mid + direction * (outer + 3 * scale),
                mid + direction * (outer + (i % 3 == 0 ? 9 : 6) * scale), ink.WithAlpha(0.5f));
        }
        var scan = (float) _timing.RealTime.TotalSeconds * 0.8f;
        if (Active)
            h.DrawLine(mid, mid + new Vector2(MathF.Cos(scan), MathF.Sin(scan)) * actual, ink.WithAlpha(0.42f));
        // Central emitter silhouette and four angled instrument marks.
        h.DrawRect(new UIBox2(mid - new Vector2(7, 5) * scale, mid + new Vector2(7, 5) * scale), ink.WithAlpha(0.75f));
        h.DrawLine(mid - new Vector2(0, 10) * scale, mid + new Vector2(0, 10) * scale, ink);
        for (var i = 0; i < 4; i++)
        {
            var angle = MathF.PI / 4 + i * MathF.PI / 2;
            var dir = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var tangent = new Vector2(-dir.Y, dir.X);
            var p = mid + dir * (outer - 10 * scale);
            h.DrawLine(p, p - dir * (8 * scale) + tangent * (4 * scale), ink.WithAlpha(0.55f));
            h.DrawLine(p, p - dir * (8 * scale) - tangent * (4 * scale), ink.WithAlpha(0.55f));
        }
    }
}

public sealed class SWFieldChargeBar : Control
{
    public bool Particle;
    public int Charge;
    public SWFieldChargeBar() { MinHeight = 18; }

    protected override void Draw(DrawingHandleScreen h)
    {
        base.Draw(h);
        var ink = Particle ? Color.FromHex("#F7B65F") : Color.FromHex("#5DE8F0");
        var gap = 2f * UIScale;
        var width = (PixelWidth - 19 * gap) / 20f;
        for (var i = 0; i < 20; i++)
        {
            var start = i * (width + gap);
            var fill = Charge >= (i + 1) * 50 ? 0.9f : 0.13f;
            h.DrawRect(new UIBox2(start, 0, start + width, PixelHeight), ink.WithAlpha(fill));
        }
    }
}

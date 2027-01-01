using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Controls;
using Content.Client.Resources;
using Content.Client._SW.UserInterface;
using Robust.Client.ResourceManagement;
using Content.Shared._SW.Holocomm;
using Content.Shared.GameTicking;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Player;

namespace Content.Client._SW.Holocomm;

public sealed partial class SWHolocommHudSystem : EntitySystem
{
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    private const float RevealDuration = 1.2f;
    private const float ExitDuration = 0.42f;
    private const float ChangeDuration = 0.65f;
    private SWHolocommHudGlass? _exit;
    private float _exitTime;
    private float _exitBrightness;
    private readonly Dictionary<string, float> _changes = new();
    private readonly List<string> _finishedChanges = new();
    private Vector2? _travelFrom;
    private string? _selectedFrom;
    private string? _selectedTo;
    private float _selectionTime = ChangeDuration;
    private SWHolocommHudGlass? _panel;
    private float _reveal;
    private readonly List<Control> _heading = new();
    private readonly List<Control[]> _rows = new();
    private SWHolocommHudState? _state;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<SWHolocommHudState>(OnState);
        SubscribeLocalEvent<LocalPlayerAttachedEvent>(_ => Attach());
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => Clear());
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Clear());
        _ui.OnScreenChanged += OnScreenChanged;
    }

    private void Attach()
    {
        Clear();
        RaiseNetworkEvent(new SWHolocommHudRefresh());
    }

    private void OnState(SWHolocommHudState state, EntitySessionEventArgs args)
    {
        if (_players.LocalEntity is not { } body || GetNetEntity(body) != state.Body)
            return;
        if (state.Number == 0)
        {
            StartExit();
            return;
        }
        if (_state == null)
        {
            _exit?.Dispose();
            _exit = null;
            _reveal = 0;
        }
        else
        {
            var old = _state.Presets.ToDictionary(p => p.Id);
            foreach (var preset in state.Presets)
            {
                if (old.TryGetValue(preset.Id, out var previous))
                {
                    if (previous.Frequency != preset.Frequency)
                        _changes[preset.Id] = 0;
                }
                else
                    _changes[preset.Id] = 0;
            }
            var from = _state.Presets.FirstOrDefault(p => p.Selected)?.Id;
            var to = state.Presets.FirstOrDefault(p => p.Selected)?.Id;
            if (from != to)
            {
                _travelFrom = null;
                if (_panel != null && _panel.TryTravelPosition(out var moving))
                    _travelFrom = moving;
                else if (_panel != null)
                {
                    var index = Array.FindIndex(_state.Presets, p => p.Id == from);
                    if (index >= 0 && index < _rows.Count && _rows[index][0].PixelHeight > 0)
                        _travelFrom = (_rows[index][0].GlobalPosition - _panel.GlobalPosition) + new Vector2(0, _rows[index][0].Size.Y / 2f);
                }
                _selectedFrom = from;
                _selectedTo = to;
                _selectionTime = 0;
            }
        }
        _state = state;
        Draw();
    }

    private void OnScreenChanged((UIScreen? Old, UIScreen? New) screens)
    {
        _exit?.Dispose();
        _exit = null;
        Draw();
    }

    private void StartExit()
    {
        if (_state == null) return;
        if (_panel?.Parent is LayoutContainer viewport)
        {
            var size = _panel.Size;
            _exitBrightness = _panel.Reveal;
            _panel.Dispose();
            _panel = null;
            _exit?.Dispose();
            _exit = new SWHolocommHudGlass { MinSize = size, Reveal = _exitBrightness, MouseFilter = Control.MouseFilterMode.Ignore };
            viewport.AddChild(_exit);
            LayoutContainer.SetAnchorPreset(_exit, LayoutContainer.LayoutPreset.TopLeft);
            LayoutContainer.SetMarginLeft(_exit, 100);
            LayoutContainer.SetMarginTop(_exit, 80);
            _exitTime = 0;
        }
        _state = null;
        _reveal = 0;
        _heading.Clear();
        _rows.Clear();
        _changes.Clear();
        _selectionTime = ChangeDuration;
        _travelFrom = null;
    }

    private void Clear()
    {
        _exit?.Dispose();
        _exit = null;
        _changes.Clear();
        _selectionTime = ChangeDuration;
        _travelFrom = null;
        _state = null;
        _reveal = 0;
        _heading.Clear();
        _rows.Clear();
        _panel?.Dispose();
        _panel = null;
    }

    private void Draw()
    {
        _heading.Clear();
        _rows.Clear();
        _panel?.Dispose();
        _panel = null;
        if (_state is not { } state || _ui.ActiveScreen is not InGameScreen screen ||
            screen.GetWidget<MainViewport>()?.Parent is not LayoutContainer viewport)
            return;

        var cyan = Color.FromHex("#9DEEF2");
        var font = IoCManager.Resolve<IResourceCache>().GetFont(SWTerminalStyle.RegularFont, 11);
        var bold = IoCManager.Resolve<IResourceCache>().GetFont(SWTerminalStyle.BoldFont, 13);
        var lines = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 3,
            MinWidth = 250,
            Margin = new Thickness(12, 8, 12, 8),
            MouseFilter = Control.MouseFilterMode.Ignore,
        };
        var heading = new Label { Text = Loc.GetString("sw-holocomm-hud-label"), FontOverride = font, FontColorOverride = cyan, MouseFilter = Control.MouseFilterMode.Ignore };
        lines.AddChild(heading);
        _heading.Add(heading);
        var code = new Label { Text = state.Number.ToString("D6"), FontOverride = bold, FontColorOverride = cyan, MouseFilter = Control.MouseFilterMode.Ignore };
        lines.AddChild(code);
        _heading.Add(code);
        var separator = new PanelContainer { MinHeight = 1, Margin = new Thickness(0, 3, 0, 3), PanelOverride = new StyleBoxFlat { BackgroundColor = cyan.WithAlpha(0.35f) }, MouseFilter = Control.MouseFilterMode.Ignore };
        lines.AddChild(separator);
        _heading.Add(separator);
        var grid = new GridContainer
        {
            Columns = 4,
            HSeparationOverride = 4,
            VSeparationOverride = 3,
            MouseFilter = Control.MouseFilterMode.Ignore,
        };
        foreach (var preset in state.Presets)
        {
            var name = Loc.TryGetString($"sw-holocomm-hud-channel-{preset.Id}", out var shortName)
                ? shortName : preset.Name;
            var key = preset.Selected ? (preset.Key.Length == 0 ? ";" : $"; {preset.Key}") : preset.Key;
            Control[] cells =
            [
                new SWHolocommHudMarker(preset.Selected),
                new SWHolocommHudCell { Text = name, FontOverride = font, FontColorOverride = preset.Selected ? Color.White : cyan, MouseFilter = Control.MouseFilterMode.Ignore },
                new SWHolocommHudCell { Text = key, FontOverride = font, FontColorOverride = cyan, MouseFilter = Control.MouseFilterMode.Ignore },
                new SWHolocommHudCell { Text = SWHolocommFrequency.Format(preset.Frequency), FontOverride = font, FontColorOverride = preset.Selected ? Color.White : cyan, MouseFilter = Control.MouseFilterMode.Ignore },
            ];
            _rows.Add(cells);
            foreach (var cell in cells)
                grid.AddChild(cell);
        }
        lines.AddChild(grid);
        _panel = new SWHolocommHudGlass { MouseFilter = Control.MouseFilterMode.Ignore };
        _panel.AddChild(lines);
        viewport.AddChild(_panel);
        LayoutContainer.SetAnchorPreset(_panel, LayoutContainer.LayoutPreset.TopLeft);
        LayoutContainer.SetMarginLeft(_panel, 100);
        LayoutContainer.SetMarginTop(_panel, 80);
        ApplyReveal();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_exit != null)
        {
            _exitTime += frameTime;
            var p = Math.Clamp(_exitTime / ExitDuration, 0f, 1f);
            _exit.Reveal = _exitBrightness * (1f - Smooth(p));
            _exit.Collapse = Smooth(p);
            if (p >= 1f) { _exit.Dispose(); _exit = null; }
        }
        if (_panel == null) return;
        var animating = _reveal < RevealDuration || _selectionTime < ChangeDuration || _changes.Count > 0;
        if (!animating) return;
        if (_reveal < RevealDuration)
            _reveal = Math.Min(RevealDuration, _reveal + frameTime);
        if (_selectionTime < ChangeDuration)
            _selectionTime = Math.Min(ChangeDuration, _selectionTime + frameTime);
        if (_changes.Count > 0)
        {
            _finishedChanges.Clear();
            foreach (var (id, elapsed) in _changes)
                if (elapsed + frameTime >= ChangeDuration)
                    _finishedChanges.Add(id);
            foreach (var id in _finishedChanges)
                _changes.Remove(id);
            if (_changes.Count > 0)
            {
                _finishedChanges.Clear();
                foreach (var id in _changes.Keys)
                    _finishedChanges.Add(id);
                foreach (var id in _finishedChanges)
                    _changes[id] += frameTime;
            }
        }
        ApplyReveal(); // Restore final opacity on the last frame.
    }

    private static float Smooth(float value)
    {
        value = Math.Clamp(value, 0f, 1f);
        return value * value * (3f - 2f * value);
    }

    private void ApplyReveal()
    {
        if (_panel == null)
            return;
        var progress = _reveal / RevealDuration;
        _panel.Reveal = Smooth(progress / 0.65f);
        _panel.Scan = progress < 1f ? Smooth(progress) : -1f;
        Control? target = null;
        for (var i = 0; i < _state!.Presets.Length && i < _rows.Count; i++)
            if (_state.Presets[i].Id == _selectedTo)
            {
                target = _rows[i][0];
                break;
            }
        _panel.TravelFrom = _travelFrom;
        _panel.TravelTarget = target;
        _panel.TravelProgress = Smooth(_selectionTime / ChangeDuration);
        var travelling = _travelFrom != null && target is { PixelHeight: > 0 } && _selectionTime < ChangeDuration;
        var headingAlpha = Smooth((progress - 0.12f) / 0.24f);
        foreach (var control in _heading)
            control.Modulate = Color.White.WithAlpha(headingAlpha);
        for (var i = 0; i < _rows.Count; i++)
        {
            var delay = 0.30f + 0.4f * i / Math.Max(1, _rows.Count);
            var alpha = Smooth((progress - delay) / 0.27f);
            var preset = _state!.Presets[i];
            var selection = _selectionTime / ChangeDuration;
            var wave = _changes.TryGetValue(preset.Id, out var change) ? change / ChangeDuration : -1f;
            for (var column = 0; column < _rows[i].Length; column++)
            {
                var control = _rows[i][column];
                control.Modulate = Color.White.WithAlpha(alpha);
                if (control is SWHolocommHudMarker marker)
                {
                    marker.Transition = selection;
                    marker.From = preset.Id == _selectedFrom;
                    marker.To = preset.Id == _selectedTo;
                    marker.Suppressed = travelling && (marker.From || marker.To);
                }
                if (control is SWHolocommHudCell cell)
                {
                    cell.Wave = wave;
                    cell.Column = column - 1;
                    cell.Pulse = preset.Id == _selectedTo && selection < 1f ? MathF.Sin(selection * MathF.PI) : 0f;
                }
            }
        }
    }

}

internal sealed class SWHolocommHudGlass : PanelContainer
{
    public float Reveal = 1f;
    public float Scan = -1f;
    public float Collapse;
    public Vector2? TravelFrom;
    public Control? TravelTarget;
    public float TravelProgress = 1f;

    public bool TryTravelPosition(out Vector2 position)
    {
        position = default;
        if (TravelFrom is not { } from || TravelTarget == null || TravelTarget.PixelHeight == 0 || TravelProgress >= 1f)
            return false;
        var target = TravelTarget.GlobalPosition - GlobalPosition + new Vector2(0, TravelTarget.Size.Y / 2f);
        position = Vector2.Lerp(from, target, TravelProgress);
        return true;
    }

    protected override void Draw(DrawingHandleScreen h)
    {
        base.Draw(h);
        var ink = Color.FromHex("#54DEE5").WithAlpha(Reveal);
        var t = UIScale;
        var middle = PixelHeight / 2f;
        var half = Math.Max(0, PixelHeight * 0.5f * (1f - Collapse));
        var topEdge = middle - half;
        var bottomEdge = middle + half;
        for (var i = 0; i < 8; i++)
        {
            var left = PixelWidth * i / 8f;
            var right = PixelWidth * (i + 1) / 8f;
            h.DrawRect(new UIBox2(left, topEdge, right, bottomEdge), Color.FromHex("#06191D").WithAlpha((0.35f + i * 0.045f) * Reveal));
        }
        var c = 9 * t;
        var side = Math.Min(c, Math.Max(0, bottomEdge - topEdge));
        var glow = ink.WithAlpha(0.23f * Reveal);
        h.DrawRect(new UIBox2(0, topEdge, c, Math.Min(bottomEdge, topEdge + 3 * t)), glow);
        h.DrawRect(new UIBox2(0, topEdge, 3 * t, topEdge + side), glow);
        h.DrawRect(new UIBox2(PixelWidth - c, Math.Max(topEdge, bottomEdge - 3 * t), PixelWidth, bottomEdge), glow);
        h.DrawRect(new UIBox2(PixelWidth - 3 * t, bottomEdge - side, PixelWidth, bottomEdge), glow);
        h.DrawRect(new UIBox2(0, topEdge, c, Math.Min(bottomEdge, topEdge + t)), ink);
        h.DrawRect(new UIBox2(0, topEdge, t, topEdge + side), ink);
        h.DrawRect(new UIBox2(PixelWidth - c, Math.Max(topEdge, bottomEdge - t), PixelWidth, bottomEdge), ink);
        h.DrawRect(new UIBox2(PixelWidth - t, bottomEdge - side, PixelWidth, bottomEdge), ink);
        if (Collapse > 0f)
            h.DrawRect(new UIBox2(0, Math.Max(0, middle - t), PixelWidth, Math.Min(PixelHeight, middle + t)), ink.WithAlpha(0.8f * Reveal));
        if (TryTravelPosition(out var travel))
        {
            var pos = travel * UIScale;
            var y = Math.Clamp(pos.Y, 0, PixelHeight);
            var x = Math.Clamp(pos.X, 0, PixelWidth);
            var trail = 8 * t;
            h.DrawRect(new UIBox2(x, Math.Max(0, y - trail), Math.Min(PixelWidth, x + 3 * t), Math.Min(PixelHeight, y + trail)), ink.WithAlpha(0.18f));
            h.DrawRect(new UIBox2(x, Math.Max(0, y - 4 * t), Math.Min(PixelWidth, x + 2 * t), Math.Min(PixelHeight, y + 4 * t)), ink);
        }
        if (Scan >= 0f)
        {
            var y = Scan * PixelHeight;
            var tail = 14 * t;
            var top = Math.Max(0, y - tail);
            h.DrawRect(new UIBox2(0, top, PixelWidth, y), ink.WithAlpha(0.05f * Reveal));
            h.DrawRect(new UIBox2(0, Math.Max(0, y - t), PixelWidth, y), ink.WithAlpha(0.35f * Reveal));
        }
    }
}

internal sealed class SWHolocommHudCell : Label
{
    public float Wave = -1f;
    public float Pulse;
    public int Column;
    protected override void Draw(DrawingHandleScreen h)
    {
        if (Pulse > 0f)
            h.DrawRect(new UIBox2(0, 0, PixelWidth, PixelHeight), Color.FromHex("#70F9FF").WithAlpha(0.13f * Pulse));
        if (Wave >= 0f)
        {
            var x = (Wave * 4f - Column) * PixelWidth;
            var left = Math.Clamp(x - 14 * UIScale, 0, PixelWidth);
            var right = Math.Clamp(x, 0, PixelWidth);
            if (right > left)
                h.DrawRect(new UIBox2(left, 0, right, PixelHeight), Color.FromHex("#70F9FF").WithAlpha(0.28f * (1f - Wave)));
        }
        base.Draw(h);
    }
}

internal sealed class SWHolocommHudMarker(bool active) : Control
{
    public bool From;
    public bool To;
    public bool Suppressed;
    public float Transition = 1f;
    protected override void Draw(DrawingHandleScreen h)
    {
        base.Draw(h);
        var alpha = active ? 1f : 0f;
        if (Transition < 1f && From) alpha = 1f - Transition;
        if (Transition < 1f && To) alpha = Transition;
        if (!Suppressed && alpha > 0f)
            h.DrawRect(new UIBox2(0, 2 * UIScale, 2 * UIScale, PixelHeight - 2 * UIScale), Color.FromHex("#70F9FF").WithAlpha(alpha));
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize) => new(4, 12);
}

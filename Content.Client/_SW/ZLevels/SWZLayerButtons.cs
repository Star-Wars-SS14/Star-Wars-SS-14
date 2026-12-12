using System.Globalization;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._SW.ZLevels;

/// <summary>Shared physical Z navigation for the mapping toolbar and spectator HUD.</summary>
public sealed class SWZLayerButtons : BoxContainer
{
    [Dependency] private readonly IEntityManager _entities = default!;

    private readonly BoxContainer _buttons = new() { Orientation = LayoutOrientation.Horizontal, Visible = false };
    private readonly Button _down = new() { Text = "Z ↓", MinWidth = 44 };
    private readonly Label _level = new() { MinWidth = 36, Align = Label.AlignMode.Center };
    private readonly Button _up = new() { Text = "Z ↑", MinWidth = 44 };
    private int? _last;
    public bool Editing { get; set; }

    public SWZLayerButtons()
    {
        IoCManager.InjectDependencies(this);
        _down.ToolTip = Loc.GetString("sw-zlevels-nav-below");
        _up.ToolTip = Loc.GetString("sw-zlevels-nav-above");
        _down.OnPressed += _ => Switch(-1);
        _up.OnPressed += _ => Switch(1);
        _buttons.AddChild(_down);
        _buttons.AddChild(_level);
        _buttons.AddChild(_up);
        AddChild(_buttons);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (!_entities.TrySystem<SWZLayerClientSystem>(out var system) || !system.TryGetLayer(Editing, out var layer))
        {
            _buttons.Visible = false;
            return;
        }

        _buttons.Visible = true;
        _down.Disabled = !layer.Comp.HasBelow;
        _up.Disabled = !layer.Comp.HasAbove;
        if (_last != layer.Comp.Level)
        {
            _last = layer.Comp.Level;
            _level.Text = "Z " + layer.Comp.Level.ToString("+0;-0;0", CultureInfo.InvariantCulture);
        }
    }

    private void Switch(int direction)
    {
        if (_entities.TrySystem<SWZLayerClientSystem>(out var system))
            system.Switch(Editing, direction);
    }
}

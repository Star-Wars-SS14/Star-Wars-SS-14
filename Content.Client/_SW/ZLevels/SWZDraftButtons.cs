using Content.Shared._SW.ZLevels;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._SW.ZLevels;

/// <summary>Draft actions in the editor sidebar, separate from the compact Z selector.</summary>
public sealed class SWZDraftButtons : BoxContainer
{
    [Dependency] private readonly IEntityManager _entities = default!;
    private readonly BoxContainer _body = new() { Orientation = LayoutOrientation.Vertical, Visible = false };
    private readonly Button _down = new() { HorizontalExpand = true };
    private readonly Button _up = new() { HorizontalExpand = true };
    private readonly LineEdit _path;
    private bool _pathLoaded;
    private readonly Label _result = new() { HorizontalExpand = true };

    public SWZDraftButtons()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        var row = new GridContainer { Columns = 2, HorizontalExpand = true };
        _down.Text = Loc.GetString("sw-zdraft-add-button");
        _down.OnPressed += _ => Request(SWZDraftAction.AddBelow);
        row.AddChild(_down);
        _up.Text = Loc.GetString("sw-zdraft-add-above-button");
        _up.OnPressed += _ => Request(SWZDraftAction.AddAbove);
        row.AddChild(_up);
        _body.AddChild(row);
        _path = new LineEdit
        {
            HorizontalExpand = true,
            PlaceHolder = Loc.GetString("sw-zdraft-path-hint"),
            ToolTip = Loc.GetString("sw-zdraft-path-tooltip"),
        };
        _path.OnTextChanged += args =>
        {
            if (_entities.TrySystem<SWZLayerClientSystem>(out var system))
                system.DraftPath = args.Text;
        };
        _body.AddChild(_path);
        var save = new Button { Text = Loc.GetString("sw-zdraft-save-button"), HorizontalExpand = true };
        save.OnPressed += _ => Request(SWZDraftAction.Save);
        _body.AddChild(save);
        var open = new Button { Text = Loc.GetString("sw-zdraft-open-button"), HorizontalExpand = true };
        open.OnPressed += _ => Request(SWZDraftAction.OpenLatest);
        _body.AddChild(open);
        _body.AddChild(_result);
        AddChild(_body);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (!_entities.TrySystem<SWZLayerClientSystem>(out var system) || !system.TryGetLayer(true, out var layer))
        {
            _body.Visible = false;
            return;
        }

        _body.Visible = true;
        if (!_pathLoaded)
        {
            _pathLoaded = true;
            _path.Text = system.DraftPath;
        }
        _down.Disabled = layer.Comp.HasBelow;
        _up.Disabled = layer.Comp.HasAbove;
        _result.Visible = system.LastDraftResult != null;
        if (_result.Text != system.LastDraftResult)
            _result.Text = system.LastDraftResult ?? string.Empty;
    }

    private void Request(SWZDraftAction action)
    {
        if (_entities.TrySystem<SWZLayerClientSystem>(out var system))
            system.RequestDraft(action);
    }
}

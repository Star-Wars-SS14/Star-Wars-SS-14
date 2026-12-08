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
    private readonly Button _add = new() { HorizontalExpand = true };
    private readonly Label _result = new() { HorizontalExpand = true };

    public SWZDraftButtons()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        var row = new GridContainer { Columns = 2, HorizontalExpand = true };
        _add.Text = Loc.GetString("sw-zdraft-add-button");
        _add.OnPressed += _ => Request(SWZDraftAction.AddBelow);
        row.AddChild(_add);
        var save = new Button { Text = Loc.GetString("sw-zdraft-save-button"), HorizontalExpand = true };
        save.OnPressed += _ => Request(SWZDraftAction.Save);
        row.AddChild(save);
        _body.AddChild(row);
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
        _add.Disabled = layer.Comp.HasBelow;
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

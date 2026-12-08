using Content.Client.Mapping;
using Content.Shared._SW.ZLevels;
using Content.Shared.Ghost;
using Robust.Client.Player;
using Robust.Client.State;
using Robust.Shared.Console;

namespace Content.Client._SW.ZLevels;

public sealed class SWZLayerClientSystem : EntitySystem
{
    [Dependency] private readonly IPlayerManager _players = default!;
    [Dependency] private readonly IStateManager _states = default!;
    [Dependency] private readonly IConsoleHost _console = default!;
    private float _pendingEditorSeconds;
    public string DraftPath { get; set; } = string.Empty;
    public string? LastDraftResult { get; private set; }

    public override void Initialize()
    {
        SubscribeNetworkEvent<SWZDraftResult>(result => LastDraftResult = result.Message);
    }

    public bool RequestDraft(SWZDraftAction action, bool onlyStack = false)
    {
        if (_states.CurrentState is not MappingState editor ||
            !TryGetLayer(true, out var layer) ||
            onlyStack && !layer.Comp.HasAbove && !layer.Comp.HasBelow && string.IsNullOrWhiteSpace(DraftPath))
            return false;

        if (action != SWZDraftAction.Save)
            editor.ResetToolsForLayerSwitch();
        LastDraftResult = Loc.GetString("sw-zdraft-working");
        RaiseNetworkEvent(new SWZDraftRequest(GetNetEntity(layer.Owner), action,
            action is SWZDraftAction.Save or SWZDraftAction.OpenLatest ? DraftPath : string.Empty));
        return true;
    }

    public void RequestEditor() => _pendingEditorSeconds = 20f;

    public override void FrameUpdate(float frameTime)
    {
        if (_pendingEditorSeconds <= 0f)
            return;
        _pendingEditorSeconds -= frameTime;
        // The command and the replacement admin ghost travel through different
        // channels. Applying mapper lighting before ghost attach loses it.
        if (!TryGetLayer(true, out _))
            return;

        _pendingEditorSeconds = 0f;
        if (_states.CurrentState is not MappingState)
            _states.RequestStateChange<MappingState>();
        _console.ExecuteCommand("mappingclientsidesetup");
    }

    public bool TryGetLayer(bool editing, out Entity<SWZLayerNavigationComponent> layer)
    {
        layer = default;
        if (_players.LocalEntity is not { } player ||
            !TryComp<GhostComponent>(player, out var ghost) ||
            !editing && ghost.CanReturnToBody ||
            !TryComp<TransformComponent>(player, out var transform) ||
            transform.MapUid is not { } map ||
            !TryComp<SWZLayerNavigationComponent>(map, out var metadata) ||
            metadata.Editing != editing)
            return false;

        layer = (map, metadata);
        return true;
    }

    public void Switch(bool editing, int direction)
    {
        if (!TryGetLayer(editing, out var layer) ||
            !(direction == -1 && layer.Comp.HasBelow || direction == 1 && layer.Comp.HasAbove))
            return;

        if (editing && _states.CurrentState is MappingState state)
            state.ResetToolsForLayerSwitch();

        RaiseNetworkEvent(new SWZSwitchLayerEvent(GetNetEntity(layer.Owner), direction));
    }
}

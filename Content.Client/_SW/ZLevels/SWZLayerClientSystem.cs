using Content.Client.Mapping;
using Content.Shared._SW.ZLevels;
using Content.Shared.Ghost;
using Robust.Client.Player;
using Robust.Client.State;

namespace Content.Client._SW.ZLevels;

public sealed class SWZLayerClientSystem : EntitySystem
{
    [Dependency] private readonly IPlayerManager _players = default!;
    [Dependency] private readonly IStateManager _states = default!;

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

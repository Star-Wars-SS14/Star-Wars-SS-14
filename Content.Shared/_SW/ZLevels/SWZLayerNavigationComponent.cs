using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._SW.ZLevels;

/// <summary>Replicated map metadata for the observer and authoring controls; never belongs in saved map YAML.</summary>
[RegisterComponent, UnsavedComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SWZLayerNavigationComponent : Component
{
    [AutoNetworkedField] public int Level;
    [AutoNetworkedField] public bool HasAbove;
    [AutoNetworkedField] public bool HasBelow;
    [AutoNetworkedField] public bool Editing;
}

[Serializable, NetSerializable]
public sealed class SWZSwitchLayerEvent(NetEntity currentMap, int step) : EntityEventArgs
{
    public readonly NetEntity CurrentMap = currentMap;
    public readonly int Step = step;
}

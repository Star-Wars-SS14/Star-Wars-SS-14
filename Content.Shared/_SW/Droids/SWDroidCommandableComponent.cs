using Robust.Shared.GameStates;

namespace Content.Shared._SW.Droids;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SWDroidCommandableComponent : Component
{
    [DataField, AutoNetworkedField]
    public string Faction = string.Empty;

    [DataField, AutoNetworkedField]
    public EntityUid? ActiveCommander;

    [DataField, AutoNetworkedField]
    public int ActiveCommanderRank;

    /// <summary>Whether the current commander last took control through the defence console.</summary>
    public bool DefenceCommand;

    [DataField]
    public float CommandRange = 3f;
}

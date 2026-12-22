using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.Shared._SW.PDA;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SWPdaTerminalComponent : Component
{
    [DataField, AutoNetworkedField]
    public LocId FactionName = "sw-pda-faction-unknown";

    [DataField, AutoNetworkedField]
    public string FactionId = string.Empty;

    [DataField, AutoNetworkedField]
    public Color FactionColor = Color.White;

    /// <summary>
    /// Chassis body colour of the PDA window, meant to match the item sprite's body.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Color ChassisColor = Color.FromHex("#2b3138");

    [DataField, AutoNetworkedField]
    public List<LocId> PropagandaLines = new();

    [DataField]
    public SoundPathSpecifier SelectSound = new("/Audio/_SW/board/beep_board.ogg");
}

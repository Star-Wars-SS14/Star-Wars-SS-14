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

    /// <summary>
    /// Faction style key used by the client terminal theme (for example "sobrik").
    /// Lets sub-factions use their own accent instead of the major faction's one.
    /// </summary>
    [DataField, AutoNetworkedField]
    public string FactionStyleId = string.Empty;

    [DataField, AutoNetworkedField]
    public Color FactionColor = Color.White;

    /// <summary>
    /// Secondary tint used by the PDA screen shader for the sweep highlight.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Color FactionSilkColor = Color.FromHex("#ffffff");

    /// <summary>
    /// Chassis body colour of the PDA window, meant to match the item sprite's body.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Color ChassisColor = Color.FromHex("#2b3138");

    [DataField, AutoNetworkedField]
    public List<LocId> PropagandaLines = new();

    [DataField]
    public SoundPathSpecifier SelectSound = new("/Audio/_SW/board/beep_board.ogg");

    /// <summary>
    /// Server-side revision of the bank card slot contents. Stamped on UI state and balance messages
    /// so the client can reject stale updates after a card is removed or replaced.
    /// </summary>
    public uint BankCardRevision;
}

using Robust.Shared.Audio;

namespace Content.Shared._SW.Economy;

/// <summary>
/// Marker for a Calicomp spire-monitor console. Read-only aggregate view of all
/// SWFactionSpire entities; carries no per-spire state of its own.
/// </summary>
[RegisterComponent]
public sealed partial class SWSpireMonitorComponent : Component
{
    /// <summary>
    /// Beep played when a row is selected (server ping), prototype-configurable.
    /// </summary>
    [DataField]
    public SoundSpecifier SelectSound = new SoundPathSpecifier("/Audio/_SW/board/beep_board.ogg");
}
using Robust.Shared.GameStates;
using Robust.Shared.Localization;

namespace Content.Shared._SW.Item;

/// <summary>
/// SW: prevents equipping while any of the listed inventory slots is occupied.
/// Used by respirator helmets: the mask slot must be free before equipping.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SWRequireFreeSlotsComponent : Component
{
    /// <summary>
    /// Inventory slot names that must be empty for the equip attempt to succeed.
    /// </summary>
    [DataField, AutoNetworkedField]
    public List<string> Slots = new() { "mask" };

    /// <summary>
    /// Loc-id of the refusal reason shown when the attempt is cancelled.
    /// </summary>
    [DataField]
    public LocId Reason = "sw-require-free-slots-blocked";
}

using Content.Shared.Inventory;
using Robust.Shared.GameStates;

namespace Content.Shared._SW.Item;

/// <summary>
/// Applies activation/insertion restrictions to inventory slots whose flags
/// intersect BlockedSlots (back and suitStorage by default).
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class SWItemToggleBlockedSlotsComponent : Component
{
    /// <summary>
    /// Inventory slot flags that refuse the item while its ItemToggle is active.
    /// </summary>
    [DataField]
    public SlotFlags BlockedSlots = SlotFlags.BACK | SlotFlags.SUITSTORAGE;
}
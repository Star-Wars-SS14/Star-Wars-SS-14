using Content.Shared.Clothing.Components;
using Content.Shared.DoAfter;
using Content.Shared.Hands.Components;
using Content.Shared.Inventory;
using Robust.Shared.Containers;
using Robust.Shared.Serialization;

namespace Content.Shared.Clothing.EntitySystems;

public abstract partial class ClothingSystem
{
    [Dependency] private SharedDoAfterSystem _swDoAfter = default!;
    [Dependency] private SharedContainerSystem _swContainers = default!;

    private bool SWTryStartDelayedQuickEquip(
        Entity<ClothingComponent> item,
        Entity<InventoryComponent, HandsComponent> user,
        SlotDefinition slot,
        EntityUid oldItem,
        ClothingComponent? oldClothing)
    {
        var equipDelay = (item.Comp.Slots & slot.SlotFlags) != 0 ? item.Comp.EquipDelay : TimeSpan.Zero;
        var unequipDelay = oldClothing != null && (oldClothing.Slots & slot.SlotFlags) != 0
            ? oldClothing.UnequipDelay
            : TimeSpan.Zero;
        if (equipDelay <= TimeSpan.Zero && unequipDelay <= TimeSpan.Zero)
            return false;

        if (equipDelay < TimeSpan.Zero)
            equipDelay = TimeSpan.Zero;
        if (unequipDelay < TimeSpan.Zero)
            unequipDelay = TimeSpan.Zero;

        // A failed attempt must not fall through to the immediate swap.
        if (!_invSystem.CanUnequip(user, slot.Name, out _, inventory: user) ||
            _handsSystem.GetActiveHand((user.Owner, user.Comp2)) is not { } hand ||
            _handsSystem.GetActiveItem((user.Owner, user.Comp2)) != item.Owner)
            return true;

        var ev = new SWQuickEquipSwapDoAfterEvent(slot.Name, hand, GetNetEntity(oldItem));
        var args = new DoAfterArgs(EntityManager, user, equipDelay + unequipDelay, ev, item, user, item)
        {
            NeedHand = true,
            BreakOnMove = (equipDelay > TimeSpan.Zero && !item.Comp.EquipWhileMoving) ||
                (unequipDelay > TimeSpan.Zero && oldClothing != null && !oldClothing.EquipWhileMoving),
        };
        _swDoAfter.TryStartDoAfter(args);
        return true;
    }

    [SubscribeLocalEvent]
    private void SWOnQuickEquipSwapDoAfter(Entity<ClothingComponent> item, ref SWQuickEquipSwapDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target != args.User ||
            !InventoryQuery.TryComp(args.User, out var inventory) ||
            !_handsQuery.TryComp(args.User, out var hands) ||
            _handsSystem.GetActiveHand((args.User, hands)) != args.Hand ||
            _handsSystem.GetActiveItem((args.User, hands)) != item.Owner ||
            !_invSystem.TryGetSlotEntity(args.User, args.Slot, out var oldItem, inventory) ||
            GetNetEntity(oldItem.Value) != args.OldItem ||
            !item.Comp.QuickEquip ||
            (ClothingQuery.TryComp(oldItem, out var oldClothing) && !oldClothing.QuickEquip))
            return;

        SlotDefinition? slot = null;
        foreach (var candidate in inventory.Slots)
        {
            if (candidate.Name == args.Slot)
            {
                slot = candidate;
                break;
            }
        }

        if (slot == null || (item.Comp.Slots & slot.SlotFlags) == 0 ||
            !_invSystem.CanEquip(args.User, item, args.Slot, out _, slot, inventory, item, assumeEmpty: true) ||
            !_invSystem.CanUnequip(args.User, args.Slot, out _, inventory: inventory))
            return;

        if (!_invSystem.TryUnequip(args.User, args.User, args.Slot, out var removed, silent: true,
                inventory: inventory, predicted: true, checkDoafter: false, triggerHandContact: true) || removed != oldItem)
            return;

        if (_invSystem.TryEquip(args.User, item, args.Slot, inventory: inventory, clothing: item,
                predicted: true, checkDoafter: false, triggerHandContact: true))
        {
            if (!TerminatingOrDeleted(oldItem.Value) && !EntityManager.IsQueuedForDeletion(oldItem.Value) &&
                !_swContainers.IsEntityInContainer(oldItem.Value))
                _handsSystem.PickupOrDrop(args.User, oldItem.Value, handsComp: hands);
            args.Handled = true;
            return;
        }

        // Respect special unequip effects; restore only an ordinary item still on the ground.
        if (TerminatingOrDeleted(oldItem.Value) || EntityManager.IsQueuedForDeletion(oldItem.Value) ||
            _swContainers.IsEntityInContainer(oldItem.Value))
            return;

        if (!_invSystem.TryEquip(args.User, oldItem.Value, args.Slot, silent: true, predicted: true,
                inventory: inventory, checkDoafter: false, triggerHandContact: true))
            _handsSystem.TryPickupAnyHand(args.User, oldItem.Value, handsComp: hands);
    }
}

[Serializable, NetSerializable]
public sealed partial class SWQuickEquipSwapDoAfterEvent : DoAfterEvent
{
    public string Slot;
    public string Hand;
    public NetEntity OldItem;

    public SWQuickEquipSwapDoAfterEvent(string slot, string hand, NetEntity oldItem)
    {
        Slot = slot;
        Hand = hand;
        OldItem = oldItem;
    }

    public override DoAfterEvent Clone() => new SWQuickEquipSwapDoAfterEvent(Slot, Hand, OldItem);
}

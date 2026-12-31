using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;

namespace Content.Shared._SW.Item;

/// <summary>
/// SW: cancels equip attempts while any slot listed on the component is occupied.
/// </summary>
public sealed partial class SWRequireFreeSlotsSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWRequireFreeSlotsComponent, BeingEquippedAttemptEvent>(OnBeingEquipped);
    }

    private void OnBeingEquipped(Entity<SWRequireFreeSlotsComponent> ent, ref BeingEquippedAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        foreach (var slot in ent.Comp.Slots)
        {
            if (!_inventory.TryGetSlotContainer(args.EquipTarget, slot, out var container, out _))
                continue;

            if (container.ContainedEntity == null)
                continue;

            args.Reason = ent.Comp.Reason;
            args.Cancel();
            return;
        }
    }
}

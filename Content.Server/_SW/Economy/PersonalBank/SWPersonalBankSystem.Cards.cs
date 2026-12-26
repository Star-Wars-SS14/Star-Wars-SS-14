using System.Linq;
using Content.Shared._SW.PDA; // SW: terminal check for the bank slot
using Content.Shared.Containers.ItemSlots; // SW: ItemSlotsSystem for PDA bank slot
using Content.Shared.Hands.Components;
using Content.Shared.Inventory;
using Content.Shared.Mind.Components;
using Content.Shared.PDA; // SW: PdaComponent bank slot id
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.Economy.PersonalBank;

public sealed partial class SWPersonalBankSystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private MetaDataSystem _metadata = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!; // SW: bank card slot

    private static readonly EntProtoId CardPrototype = "SWPersonalBankCard";

    private void OnMindAdded(Entity<InventoryComponent> body, ref MindAddedMessage args)
    {
        if (args.Mind.Comp.UserId != null && _mobs.IsAlive(body) && HasComp<HandsComponent>(body))
            IssueCard(body, args.Mind.Owner);
    }

    private void IssueCard(EntityUid body, EntityUid mind, bool inHand = false)
    {
        // Changing bodies or losing the card must never mint another copy.
        if (HasComp<SWPersonalBankAccountComponent>(mind))
            return;

        // A deferred issue must not replace the card currently presented to the terminal.
        if (inHand && (!_hands.TryGetEmptyHand((body, null), out _) ||
                       _hands.EnumerateHeld(body).Any(item => HasComp<SWPersonalBankCardComponent>(item))))
            return;

        var card = Spawn(CardPrototype);
        if ((inHand || !TryStoreCard(body, card)) && !_hands.TryPickupAnyHand(body, card, animate: false))
        {
            // With a completely full loadout, defer issuance until the player has space at an ATM.
            QueueDel(card);
            return;
        }

        Comp<SWPersonalBankCardComponent>(card).Mind = mind;
        EnsureComp<SWPersonalBankAccountComponent>(mind).Card = card;
        _metadata.SetEntityName(card, Loc.GetString("sw-personal-bank-card-name", ("name", Name(body))));
    }

    private bool TryStoreCard(EntityUid body, EntityUid card)
    {
        // SW: try the PDA bank slot first (PDA usually sits in the id slot).
        if (_inventory.TryGetContainerSlotEnumerator((body, null), out var idSlots, SlotFlags.IDCARD))
        {
            while (idSlots.NextItem(out var idItem))
            {
                if (TryComp<PdaComponent>(idItem, out _) &&
                    HasComp<SWPdaTerminalComponent>(idItem) &&
                    _itemSlots.TryInsert(idItem, PdaComponent.PdaBankSlotId, card, body))
                    return true;
            }
        }

        if (_inventory.TryGetContainerSlotEnumerator((body, null), out var bags, SlotFlags.BACK | SlotFlags.BELT))
        {
            while (bags.NextItem(out var bag))
            {
                if (TryComp<StorageComponent>(bag, out var storage) &&
                    _storage.Insert(bag, card, out _, storageComp: storage, playSound: false))
                    return true;
            }
        }

        if (_inventory.TryGetContainerSlotEnumerator((body, null), out var pockets, SlotFlags.POCKET))
        {
            while (pockets.MoveNext(out var pocket))
            {
                if (pocket.ContainedEntity == null && _inventory.TryEquip(body, card, pocket.ID, silent: true))
                    return true;
            }
        }

        return false;
    }
}

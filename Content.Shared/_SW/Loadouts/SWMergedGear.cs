using System.Linq;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Inventory;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._SW.Loadouts;

/// <summary>
/// A job's gear with the player's loadout on top: a chosen item takes the place of the job's item in that slot.
/// Equipped in one pass, in the order of the inventory's slots, so a weapon in suit storage finds the suit already on,
/// and a backpack gets its contents whoever gave it. Job gear stays the default, so bots and other spawners need nothing.
/// </summary>
public sealed class SWMergedGear : IEquipmentLoadout
{
    public Dictionary<string, EntProtoId> Equipment { get; set; } = new();

    public List<EntProtoId> Inhand { get; set; } = new();

    public Dictionary<string, List<EntProtoId>> Storage { get; set; } = new();

    /// <summary>Gear contributed by marked kit groups, used to assemble only those items.</summary>
    public SWMergedGear? SaberKit { get; private set; }

    public static SWMergedGear Build(
        StartingGearPrototype? jobGear,
        RoleLoadout? loadout,
        RoleLoadoutPrototype? role,
        IPrototypeManager protoMan,
        bool suppressSaberKit = false,
        IEnumerable<SlotDefinition>? inventorySlots = null)
    {
        var merged = new SWMergedGear();
        merged.Add(jobGear);
        var defaultSlots = jobGear == null
            ? new HashSet<string>()
            : new HashSet<string>(jobGear.Equipment.Keys);

        if (loadout == null || role == null)
            return merged;

        foreach (var group in role.Groups.OrderBy(id => protoMan.TryIndex(id, out var entry) && entry.SWSaberKit))
        {
            if (protoMan.TryIndex(group, out var groupProto) && groupProto.SWSaberKit && suppressSaberKit)
                continue;

            if (!loadout.SelectedLoadouts.TryGetValue(group, out var selected))
                continue;

            foreach (var item in selected)
            {
                if (!protoMan.TryIndex(item.Prototype, out var proto))
                    continue;

                foreach (var slot in proto.SWRemoveDefaultEquipmentSlots)
                {
                    if (defaultSlots.Remove(slot))
                        merged.Equipment.Remove(slot);
                }

                if (protoMan.TryIndex(proto.StartingGear, out var gear))
                {
                    if (groupProto?.SWSaberKit == true)
                        merged.PreserveOverwrittenPockets(gear, inventorySlots);
                    defaultSlots.ExceptWith(gear.Equipment.Keys);
                    merged.Add(gear);
                    if (groupProto?.SWSaberKit == true)
                        (merged.SaberKit ??= new SWMergedGear()).Add(gear);
                }

                if (groupProto?.SWSaberKit == true)
                    merged.PreserveOverwrittenPockets(proto, inventorySlots);
                defaultSlots.ExceptWith(proto.Equipment.Keys);
                merged.Add(proto);
                if (groupProto?.SWSaberKit == true)
                    (merged.SaberKit ??= new SWMergedGear()).Add(proto);
            }
        }

        return merged;
    }

    private void PreserveOverwrittenPockets(IEquipmentLoadout gear, IEnumerable<SlotDefinition>? inventorySlots)
    {
        if (inventorySlots == null)
            return;

        foreach (var slot in inventorySlots)
        {
            if ((slot.SlotFlags & SlotFlags.POCKET) == 0 ||
                !gear.Equipment.ContainsKey(slot.Name) || !Equipment.Remove(slot.Name, out var displaced))
                continue;
            // Inventory templates do not all have the same pockets. The normal in-hand equip path
            // keeps an overflow item at the spawn point if there is no free hand.
            Inhand.Add(displaced);
        }
    }

    private void Add(IEquipmentLoadout? gear)
    {
        if (gear == null)
            return;

        foreach (var (slot, item) in gear.Equipment)
        {
            Equipment[slot] = item;
        }

        Inhand.AddRange(gear.Inhand);

        foreach (var (slot, items) in gear.Storage)
        {
            if (!Storage.TryGetValue(slot, out var stored))
                Storage[slot] = stored = new List<EntProtoId>();

            stored.AddRange(items);
        }
    }
}

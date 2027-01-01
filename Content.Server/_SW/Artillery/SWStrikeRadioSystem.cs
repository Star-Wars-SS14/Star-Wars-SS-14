using Content.Server._SW.Holocomm;
using Content.Server.Chat.Systems;
using Content.Shared.Ghost.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.PowerCell;
using Content.Shared.PowerCell.Components;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.Artillery;

/// <summary>Delivers announcements to players carrying an active radio tuned to a requested channel.</summary>
public sealed partial class SWStrikeRadioSystem : EntitySystem
{
    [Dependency] private SWHolocommSystem _holocomm = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private PowerCellSystem _cells = default!;
    [Dependency] private SharedBatterySystem _battery = default!;

    public bool Announce(EntityUid source, MapId map, List<ProtoId<RadioChannelPrototype>> channels,
        string message, string sender, Color color, SoundSpecifier? sound)
    {
        var recipients = Recipients(source, map, channels);
        if (recipients.Count == 0)
            return false;

        _chat.DispatchFilteredAnnouncement(recipients, message, source, sender, playSound: false, colorOverride: color);
        if (sound != null)
        {
            var listeners = Filter.Empty().Merge(recipients).RemoveWhereAttachedEntity(uid => HasComp<GhostComponent>(uid));
            if (listeners.Count > 0)
                _audio.PlayGlobal(sound, listeners, true, sound.Params);
        }
        return true;
    }

    public bool PlayGhostReport(MapId map, SoundSpecifier? sound)
    {
        if (sound == null)
            return false;

        var ghosts = Filter.Empty().AddWhereAttachedEntity(uid =>
            HasComp<GhostComponent>(uid) && Transform(uid).MapID == map);
        if (ghosts.Count == 0)
            return false;

        _audio.PlayGlobal(sound, ghosts, true, sound.Params);
        return true;
    }

    private Filter Recipients(EntityUid source, MapId map, List<ProtoId<RadioChannelPrototype>> channels)
    {
        var filter = Filter.Empty();
        var radios = EntityQueryEnumerator<ActiveRadioComponent, TransformComponent>();
        while (radios.MoveNext(out var uid, out var radio, out var xform))
        {
            if (xform.MapID != map)
                continue;

            EntityUid holder;
            if (HasComp<IntrinsicRadioReceiverComponent>(uid) && HasComp<ActorComponent>(uid))
                holder = uid;
            else
            {
                if (TryComp<HeadsetComponent>(uid, out var headset))
                {
                    if (!headset.Enabled || !headset.IsEquipped)
                        continue;
                }
                else if (!TryComp<RadioSpeakerComponent>(uid, out var speaker) || !speaker.Enabled)
                    continue;

                if (!_containers.TryGetContainingContainer(uid, out var container))
                    continue;
                holder = container.Owner;
                if (!HeldOrEquipped(holder, uid))
                    continue;
            }

            if (!_power.IsPowered(uid))
                continue;
            if ((HasComp<PowerCellSlotComponent>(uid) || HasComp<BatteryComponent>(uid)) &&
                (!_cells.TryGetBatteryFromEntityOrSlot(uid, out var battery) || _battery.GetCharge(battery.Value.Owner).Charge <= 0))
                continue;
            if (!TryComp<ActorComponent>(holder, out var actor) || Transform(holder).MapID != map)
                continue;

            foreach (var id in channels)
            {
                if ((!radio.ReceiveAllChannels && !radio.Channels.Contains(id)) || !ProtoMan.TryIndex(id, out RadioChannelPrototype? channel))
                    continue;
                if (!_holocomm.CanReceiveAnnouncement(source, uid, channel, false))
                    continue;
                filter.AddPlayer(actor.PlayerSession);
                break;
            }
        }
        return filter;
    }

    private bool HeldOrEquipped(EntityUid holder, EntityUid item)
    {
        foreach (var held in _hands.EnumerateHeld((holder, null)))
            if (held == item)
                return true;
        if (_inventory.TryGetContainerSlotEnumerator((holder, null), out var slots))
            while (slots.NextItem(out var equipped))
                if (equipped == item)
                    return true;
        return false;
    }
}

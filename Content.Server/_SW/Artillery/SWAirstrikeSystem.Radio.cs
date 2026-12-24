using System.Numerics;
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
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.Artillery;

public sealed partial class SWAirstrikeSystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private PowerCellSystem _cells = default!;
    [Dependency] private SharedBatterySystem _battery = default!;

    private static readonly string[] ImperialChannels =
        { "SWEmpireGarnison", "SWEmpireRegular", "SWEmpireIntelligence", "SWEmpireCommander", "SWEmpirePilots" };
    private static readonly string[] Directions = { "n", "ne", "e", "se", "s", "sw", "w", "nw" };
    private static readonly SoundSpecifier Warning = new SoundPathSpecifier("/Audio/_SW/Effects/airstrike_warning.ogg");

    private void PlayFlyby(TransformComponent xform)
    {
        var position = _transform.ToMapCoordinates(xform.Coordinates);
        _audio.PlayStatic(Flyby, Filter.Pvs(position).AddInRange(position, 64f), xform.Coordinates, true,
            Flyby.Params.WithMaxDistance(64f));
    }

    private void PlayAirstrikeWarning(SWAirstrikeRuntimeComponent state, Vector2 course)
    {
        var coords = new EntityCoordinates(state.Grid, state.Center - course * 5f);
        var filter = Filter.Empty();
        var players = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (players.MoveNext(out var uid, out var actor, out var transform))
        {
            if (transform.MapID != state.Map || HasComp<GhostComponent>(uid))
                continue;
            var position = _transform.ToCoordinates(state.Grid, _transform.ToMapCoordinates(transform.Coordinates)).Position;
            var offset = position - state.Center;
            var along = Vector2.Dot(offset, course);
            var across = Vector2.Dot(offset, new Vector2(-course.Y, course.X));
            if (Math.Abs(along) <= 33f && Math.Abs(across) <= 13f)
                filter.AddPlayer(actor.PlayerSession);
        }
        if (filter.Count > 0)
            _audio.PlayStatic(Warning, filter, coords, true,
                Warning.Params.WithMaxDistance(48f).WithReferenceDistance(12f).WithRolloffFactor(0.35f));
    }

    private void SendAirstrikeReport(EntityUid source, SWAirstrikeRuntimeComponent state, Vector2 worldCourse)
    {
        var angle = MathF.Atan2(worldCourse.X, worldCourse.Y);
        var index = ((int) MathF.Round(angle / (MathF.PI / 4f)) % 8 + 8) % 8;
        var direction = Directions[index];
        var recipients = ImperialRecipients(source, state.Map);
        if (recipients.Count == 0)
            return;
        var mapPosition = _transform.ToMapCoordinates(new EntityCoordinates(state.Grid, state.Center)).Position;
        var message = Loc.GetString("sw-airstrike-radio-report",
            ("x", (int) mapPosition.X),
            ("y", (int) mapPosition.Y),
            ("direction", Loc.GetString($"sw-airstrike-direction-{direction}")));
        _chat.DispatchFilteredAnnouncement(recipients, message, source, Loc.GetString("sw-airstrike-radio-sender"), playSound: false,
            colorOverride: Color.FromHex("#d24a4a"));
        var sound = new SoundPathSpecifier($"/Audio/_SW/Effects/airstrike_radio_{direction}.ogg");
        _audio.PlayGlobal(sound, recipients, true, sound.Params);
    }

    private Filter ImperialRecipients(EntityUid source, MapId map)
    {
        var filter = Filter.Empty();
        var radios = EntityQueryEnumerator<ActiveRadioComponent, TransformComponent>();
        while (radios.MoveNext(out var uid, out var radio, out var xform))
        {
            if (xform.MapID != map)
                continue;
            EntityUid holder;
            if (HasComp<IntrinsicRadioReceiverComponent>(uid) && HasComp<ActorComponent>(uid))
            {
                holder = uid;
            }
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
                if (!AirstrikeRadioHeldOrEquipped(holder, uid))
                    continue;
            }
            if (!_power.IsPowered(uid))
                continue;
            if ((HasComp<PowerCellSlotComponent>(uid) || HasComp<BatteryComponent>(uid)) &&
                (!_cells.TryGetBatteryFromEntityOrSlot(uid, out var battery) || _battery.GetCharge(battery.Value.Owner).Charge <= 0))
                continue;
            if (!TryComp<ActorComponent>(holder, out var actor) || HasComp<GhostComponent>(holder) || Transform(holder).MapID != map)
                continue;
            foreach (var channelName in ImperialChannels)
            {
                var id = new ProtoId<RadioChannelPrototype>(channelName);
                if ((!radio.ReceiveAllChannels && !radio.Channels.Contains(id)) || !ProtoMan.TryIndex(id, out RadioChannelPrototype? channel))
                    continue;
                var send = new RadioSendAttemptEvent(channel, source);
                RaiseLocalEvent(ref send);
                RaiseLocalEvent(source, ref send);
                if (send.Cancelled)
                    continue;
                var receive = new RadioReceiveAttemptEvent(channel, source, uid);
                RaiseLocalEvent(ref receive);
                RaiseLocalEvent(uid, ref receive);
                if (receive.Cancelled)
                    continue;
                filter.AddPlayer(actor.PlayerSession);
                break;
            }
        }
        return filter;
    }

    private bool AirstrikeRadioHeldOrEquipped(EntityUid holder, EntityUid item)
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

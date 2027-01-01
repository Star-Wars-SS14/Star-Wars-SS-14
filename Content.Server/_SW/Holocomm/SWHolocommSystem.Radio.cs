using System.Linq;
using Content.Server.Radio.EntitySystems;
using Content.Server._SW.TaskSystem.RadioMissions;
using Content.Shared._SW.Holocomm;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Ghost.Components;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.Holocomm;

[ByRefEvent]
public record struct SWHolocommCrossMapAttemptEvent(string Channel, EntityUid Receiver)
{
    public bool Allowed;
}

public sealed partial class SWHolocommSystem
{
    // Scoped to the exact synchronous announcement; never grants ordinary transmissions access.
    [Dependency] private RadioSystem _radio = default!;
    [Dependency] private SharedPowerReceiverSystem _intercomPower = default!;
    private readonly Dictionary<(EntityUid Source, EntityUid Receiver, string Channel), int> _announcementChecks = new();
    private readonly Dictionary<(EntityUid Source, string Channel), int> _systemMessages = new();

    private bool IsSystemMessage(EntityUid source, RadioChannelPrototype channel)
    {
        if (_systemMessages.ContainsKey((source, channel.ID)))
            return true;
        if (IsFixedIntercom(source, channel, transmitting: true))
            return true;
        return TryComp<SWRadioMissionDeviceComponent>(source, out var mission) && mission.Installed &&
               TryComp<RadioMicrophoneComponent>(source, out var microphone) && microphone.Enabled &&
               microphone.BroadcastChannel.Id == channel.ID;
    }

    private bool IsFixedIntercom(EntityUid uid, RadioChannelPrototype channel, bool transmitting)
    {
        if (!TryComp<SWHolocommIntercomComponent>(uid, out var endpoint) || endpoint.Channel.Id != channel.ID ||
            !Transform(uid).Anchored || !TryComp<IntercomComponent>(uid, out var intercom) ||
            intercom.CurrentChannel != endpoint.Channel || !intercom.SupportedChannels.Contains(endpoint.Channel) ||
            !TryComp<EncryptionKeyHolderComponent>(uid, out var keys) || !keys.Channels.Contains(endpoint.Channel) ||
            intercom.RequiresPower && !_intercomPower.IsPowered(uid))
            return false;
        if (transmitting)
            return intercom.MicrophoneEnabled && TryComp<RadioMicrophoneComponent>(uid, out var microphone) &&
                   microphone.Enabled && microphone.BroadcastChannel == endpoint.Channel;
        return intercom.SpeakerEnabled && HasComp<ActiveRadioComponent>(uid);
    }

    public void SendSystemMessage(EntityUid messageSource, string message, ProtoId<RadioChannelPrototype> channel, EntityUid source, bool escapeMarkup = true) =>
        SendSystemMessage(messageSource, message, ProtoMan.Index(channel), source, escapeMarkup);

    /// <summary>Send one trusted SW system announcement on the current configured frequency.</summary>
    public void SendSystemMessage(EntityUid messageSource, string message, RadioChannelPrototype channel, EntityUid source, bool escapeMarkup = true)
    {
        var key = (source, channel.ID);
        _systemMessages.TryGetValue(key, out var depth);
        _systemMessages[key] = depth + 1;
        try { _radio.SendRadioMessage(messageSource, message, channel, source, escapeMarkup); }
        finally
        {
            if (depth == 0) _systemMessages.Remove(key);
            else _systemMessages[key] = depth;
        }
    }

    private bool IsAnnouncementSource(EntityUid source, string channel) =>
        _announcementChecks.Keys.Any(key => key.Source == source && key.Channel == channel);

    private void OnRadioLabel(Entity<SWHolocommComponent> ent, ref SWHolocommRadioLabelEvent args)
    {
        if (!_protected.Contains(args.Channel) || !TryGetDevice(Transform(ent.Owner).ParentUid, out var device) || device != ent.Owner)
            return;
        var preset = args.Channel == ent.Comp.Carrier.Id ? ent.Comp.Selected : args.Channel;
        if (ent.Comp.Presets.TryGetValue(preset, out var frequency) && frequency >= ent.Comp.MinFrequency && frequency <= ent.Comp.MaxFrequency)
            args.Label = SWHolocommFrequency.Format(frequency);
    }

    private void OnCrossMapAttempt(Entity<SWHolocommComponent> ent, ref SWHolocommCrossMapAttemptEvent args)
    {
        if (!_protected.Contains(args.Channel) || !HasComp<SWHolocommComponent>(args.Receiver) ||
            !TryGetDevice(Transform(ent.Owner).ParentUid, out var source) || source != ent.Owner ||
            !TryGetReceivingDevice(Transform(args.Receiver).ParentUid, out var receiver) || receiver != args.Receiver)
            return;
        args.Allowed = true;
    }

    private void OnRadioSend(ref RadioSendAttemptEvent args)
    {
        if (!_protected.Contains(args.Channel.ID))
            return;
        if (IsSystemMessage(args.RadioSource, args.Channel) ||
            IsAnnouncementSource(args.RadioSource, args.Channel.ID))
            return;
        if (!TryComp<SWHolocommComponent>(args.RadioSource, out var device) ||
            !TryGetDevice(Transform(args.RadioSource).ParentUid, out var actual) || actual != args.RadioSource ||
            !device.Presets.TryGetValue(args.Channel.ID == device.Carrier.Id ? device.Selected : args.Channel.ID, out var number) || number < device.MinFrequency || number > device.MaxFrequency)
            args.Cancelled = true;
    }

    private void OnRadioReceive(ref RadioReceiveAttemptEvent args)
    {
        if (!_protected.Contains(args.Channel.ID))
            return;
        // Observers use the engine's active intrinsic receiver and its existing channel settings.
        if (HasComp<GhostComponent>(args.RadioReceiver) && HasComp<IntrinsicRadioReceiverComponent>(args.RadioReceiver) &&
            HasComp<ActiveRadioComponent>(args.RadioReceiver))
            return;
        var key = (args.RadioSource, args.RadioReceiver, args.Channel.ID);
        if (_announcementChecks.ContainsKey(key))
            return;
        if (IsSystemMessage(args.RadioSource, args.Channel))
        {
            if (IsFixedIntercom(args.RadioReceiver, args.Channel, transmitting: false))
                return;
            if (!TryComp<SWHolocommComponent>(args.RadioReceiver, out var systemReceiver) ||
                !TryGetReceivingDevice(Transform(args.RadioReceiver).ParentUid, out var actualReceiver) || actualReceiver != args.RadioReceiver ||
                !_frequencies.TryGetValue(args.Channel.ID, out var current) || !systemReceiver.Presets.ContainsValue(current))
                args.Cancelled = true;
            return;
        }
        if (IsFixedIntercom(args.RadioReceiver, args.Channel, transmitting: false) &&
            TryComp<SWHolocommComponent>(args.RadioSource, out var intercomSource) &&
            TryGetDevice(Transform(args.RadioSource).ParentUid, out var actualSource) && actualSource == args.RadioSource &&
            intercomSource.Presets.TryGetValue(args.Channel.ID == intercomSource.Carrier.Id ? intercomSource.Selected : args.Channel.ID, out var sent) &&
            _frequencies.TryGetValue(args.Channel.ID, out var active) && sent == active)
            return;
        if (!TryComp<SWHolocommComponent>(args.RadioSource, out var source) ||
            !TryComp<SWHolocommComponent>(args.RadioReceiver, out var receiver) ||
            !TryGetDevice(Transform(args.RadioSource).ParentUid, out var sourceDevice) || sourceDevice != args.RadioSource ||
            !TryGetReceivingDevice(Transform(args.RadioReceiver).ParentUid, out var receiverDevice) || receiverDevice != args.RadioReceiver ||
            !source.Presets.TryGetValue(args.Channel.ID == source.Carrier.Id ? source.Selected : args.Channel.ID, out var frequency) || frequency < source.MinFrequency ||
            !receiver.Presets.ContainsValue(frequency))
            args.Cancelled = true;
    }

    /// <summary>Checks an explicitly invoked emergency announcement while preserving jammer and EMP events.</summary>
    public bool CanReceiveAnnouncement(EntityUid source, EntityUid receiver, RadioChannelPrototype channel, bool checkSend)
    {
        if (TryComp<SWHolocommComponent>(receiver, out var device))
        {
            var actor = Transform(receiver).ParentUid;
            if (!TryGetReceivingDevice(actor, out var equipped) || equipped != receiver || !TryGetFaction(actor, out var faction) ||
                !device.FactionChannels.TryGetValue(faction, out var channels) || !channels.Contains(channel.ID))
                return false;
        }
        var key = (source, receiver, channel.ID);
        _announcementChecks.TryGetValue(key, out var depth);
        _announcementChecks[key] = depth + 1;
        try
        {
            if (checkSend)
            {
                var send = new RadioSendAttemptEvent(channel, source);
                RaiseLocalEvent(ref send);
                RaiseLocalEvent(source, ref send);
                if (send.Cancelled)
                    return false;
            }
            var receive = new RadioReceiveAttemptEvent(channel, source, receiver);
            RaiseLocalEvent(ref receive);
            RaiseLocalEvent(receiver, ref receive);
            return !receive.Cancelled;
        }
        finally
        {
            if (depth == 0)
                _announcementChecks.Remove(key);
            else
                _announcementChecks[key] = depth;
        }
    }
}

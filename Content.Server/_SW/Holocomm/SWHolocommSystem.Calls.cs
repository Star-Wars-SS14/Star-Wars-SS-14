using System.Numerics;
using Content.Server.Chat.Systems;
using Content.Server.Chat.Managers;
using Content.Server.Administration.Logs;
using Content.Shared.Database;
using Content.Server.Radio.EntitySystems;
using Content.Shared._SW.Holocomm;
using Content.Shared.Chat;
using Content.Shared.Radio;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Player;
using Robust.Shared.Utility;
using Robust.Shared.Timing;

namespace Content.Server._SW.Holocomm;

[RegisterComponent]
public sealed partial class SWHolocommSpeakerComponent : Component;

[RegisterComponent]
public sealed partial class SWHolocommCallConfigComponent : Component
{
    [DataField] public float RingDuration = 30f;
    [DataField] public float CallDuration = 600f;
    [DataField] public float BroadcastDuration = 60f;
    [DataField] public float RetryDelay = 5f;
    [DataField] public float BroadcastDelay = 180f;
    [DataField] public SoundSpecifier RingSound = new SoundPathSpecifier("/Audio/Machines/double_ring.ogg");
    [DataField] public EntProtoId Projection = "SWHolocommProjection";
    [DataField] public ProtoId<RadioChannelPrototype> Channel = "Common";
}

public sealed partial class SWHolocommSystem
{
    [Dependency] private ChatSystem _callChat = default!;
    [Dependency] private IChatManager _callChatManager = default!;
    [Dependency] private IAdminLogManager _callLog = default!;
    [Dependency] private SharedAudioSystem _callAudio = default!;
    [Dependency] private IGameTiming _callTime = default!;
    [Dependency] private IPrototypeManager _callPrototypes = default!;

    private sealed class CallSession(EntityUid owner, bool broadcast, TimeSpan expires)
    {
        public readonly Guid Id = Guid.NewGuid();
        public readonly EntityUid Owner = owner;
        public readonly bool Broadcast = broadcast;
        public string? Faction;
        public TimeSpan Expires = expires;
        public readonly Dictionary<EntityUid, EntityUid?> Members = new();
        public bool Active;
    }

    private readonly Dictionary<EntityUid, CallSession> _calls = new();
    private readonly Dictionary<EntityUid, TimeSpan> _callCooldown = new();
    private readonly Dictionary<EntityUid, TimeSpan> _broadcastCooldown = new();
    private TimeSpan _nextCallCheck;
    private EntityUid? _filteredProjectionSpeech;
    private void InitializeCalls()
    {
        SubscribeLocalEvent<SWHolocommSpeakerComponent, EntitySpokeEvent>(OnCallSpoke,
            before: [typeof(HeadsetSystem), typeof(RadioSystem)]);
        SubscribeLocalEvent<ExpandICChatRecipientsEvent>(OnProjectionChatRecipients);
    }

    private void ResetCalls()
    {
        foreach (var call in new HashSet<CallSession>(_calls.Values))
            FinishCall(call);
        _callCooldown.Clear();
        _broadcastCooldown.Clear();
    }

    private bool CallReachable(EntityUid actor)
    {
        if (!TryGetDevice(actor, out var device) || !TryComp<SWHolocommCallConfigComponent>(device, out var config) || !_callPrototypes.TryIndex(config.Channel, out var channel))
            return false;
        var send = new RadioSendAttemptEvent(channel, device);
        RaiseLocalEvent(ref send);
        RaiseLocalEvent(device, ref send);
        var receive = new RadioReceiveAttemptEvent(channel, device, device);
        RaiseLocalEvent(ref receive);
        RaiseLocalEvent(device, ref receive);
        return !send.Cancelled && !receive.Cancelled;
    }

    private bool CallReceivable(EntityUid actor, EntityUid source)
    {
        if (!TryGetReceivingDevice(actor, out var device) ||
            !TryComp<SWHolocommCallConfigComponent>(device, out var config) ||
            !_callPrototypes.TryIndex(config.Channel, out var channel))
            return false;
        var receive = new RadioReceiveAttemptEvent(channel, source, device);
        RaiseLocalEvent(ref receive);
        RaiseLocalEvent(device, ref receive);
        return !receive.Cancelled;
    }

    private void HandleCall(EntityUid device, EntityUid actor, SWHolocommRequest msg)
    {
        if (!TryGetDevice(actor, out var actual) || actual != device || !TryComp<SWHolocommCallConfigComponent>(device, out var config))
            return;

        if (msg.Op is SWHolocommOp.Accept or SWHolocommOp.Decline or SWHolocommOp.End or SWHolocommOp.StopBroadcast)
        {
            if (msg.SessionId == Guid.Empty || !_calls.TryGetValue(actor, out var current) || current.Id != msg.SessionId)
                return;
            if (_callTime.CurTime >= current.Expires)
            {
                FinishCall(current);
                return;
            }
        }

        switch (msg.Op)
        {
            case SWHolocommOp.Dial:
                if (!TryGetIdentity(actor, out _, out _))
                {
                    PushState(actor, Loc.GetString("sw-holocomm-identity-unavailable"));
                    return;
                }
                if (_calls.ContainsKey(actor))
                {
                    PushState(actor, Loc.GetString("sw-holocomm-own-busy"));
                    return;
                }
                if (msg.Number != 0 && EnsureNumber(actor) == msg.Number)
                {
                    PushState(actor, Loc.GetString("sw-holocomm-unavailable"));
                    return;
                }
                if (!ReadyToCall(actor))
                {
                    PushState(actor, Loc.GetString("sw-holocomm-call-cooldown"));
                    return;
                }
                if (!CallReachable(actor))
                {
                    PushState(actor, Loc.GetString("sw-holocomm-call-jammed"));
                    return;
                }
                _callCooldown[actor] = _callTime.CurTime + TimeSpan.FromSeconds(config.RetryDelay);
                if (msg.Number < 100000 || msg.Number > 999999 || !TryGetSubscriber(msg.Number, out var target) || target == actor || !CallReachable(target))
                {
                    PushState(actor, Loc.GetString("sw-holocomm-unavailable"));
                    return;
                }
                if (_calls.ContainsKey(target))
                {
                    PushState(actor, Loc.GetString("sw-holocomm-busy"));
                    return;
                }
                var pending = new CallSession(actor, false, _callTime.CurTime + TimeSpan.FromSeconds(config.RingDuration));
                pending.Members.Add(actor, null);
                pending.Members.Add(target, null);
                _calls.Add(actor, pending);
                _calls.Add(target, pending);
                if (TryGetDevice(target, out var targetDevice))
                    _callAudio.PlayPvs(config.RingSound, targetDevice);
                PushState(actor);
                PushState(target, open: true);
                break;
            case SWHolocommOp.Accept:
                if (!_calls.TryGetValue(actor, out var answer) || answer.Broadcast || answer.Active || answer.Owner == actor)
                    return;
                foreach (var member in answer.Members.Keys)
                    if (!CallReachable(member)) { FinishCall(answer); return; }
                answer.Active = true;
                answer.Expires = _callTime.CurTime + TimeSpan.FromSeconds(config.CallDuration);
                foreach (var member in new List<EntityUid>(answer.Members.Keys))
                {
                    answer.Members[member] = SpawnProjection(member, config);
                    EnsureComp<SWHolocommSpeakerComponent>(member);
                    PushState(member);
                }
                break;
            case SWHolocommOp.Decline:
                if (_calls.TryGetValue(actor, out var decline) && !decline.Broadcast && !decline.Active && decline.Owner != actor)
                    FinishCall(decline);
                break;
            case SWHolocommOp.End:
                if (_calls.TryGetValue(actor, out var end) && !end.Broadcast)
                    FinishCall(end);
                break;
            case SWHolocommOp.Broadcast:
                if (!IsCommander(actor) || !TryGetFaction(actor, out var faction))
                    return;
                if (_calls.ContainsKey(actor))
                {
                    PushState(actor, Loc.GetString("sw-holocomm-own-busy"));
                    return;
                }
                if (!ReadyToBroadcast(actor))
                {
                    PushState(actor, Loc.GetString("sw-holocomm-broadcast-cooldown"));
                    return;
                }
                if (!CallReachable(actor))
                {
                    PushState(actor, Loc.GetString("sw-holocomm-call-jammed"));
                    return;
                }
                _broadcastCooldown[actor] = _callTime.CurTime + TimeSpan.FromSeconds(config.BroadcastDelay);
                var broadcast = new CallSession(actor, true, _callTime.CurTime + TimeSpan.FromSeconds(config.BroadcastDuration)) { Active = true, Faction = faction };
                broadcast.Members.Add(actor, null);
                _calls.Add(actor, broadcast);
                EnsureComp<SWHolocommSpeakerComponent>(actor);
                RefreshBroadcastMembers(broadcast, config);
                PushState(actor);
                break;
            case SWHolocommOp.StopBroadcast:
                if (_calls.TryGetValue(actor, out var stop) && stop.Broadcast && stop.Owner == actor)
                    FinishCall(stop);
                break;
        }
    }

    private bool ReadyToCall(EntityUid actor) => !_callCooldown.TryGetValue(actor, out var until) || _callTime.CurTime >= until;
    private bool ReadyToBroadcast(EntityUid actor) => !_broadcastCooldown.TryGetValue(actor, out var until) || _callTime.CurTime >= until;

    private EntityUid SpawnProjection(EntityUid actor, SWHolocommCallConfigComponent config) => Spawn(config.Projection, new EntityCoordinates(actor, Vector2.Zero));

    private void DisconnectCalls(EntityUid actor)
    {
        if (_calls.TryGetValue(actor, out var call))
            FinishCall(call);
        foreach (var broadcast in new HashSet<CallSession>(_calls.Values))
            if (broadcast.Broadcast && broadcast.Members.ContainsKey(actor))
                RemoveCallMember(broadcast, actor);
    }
    private void FinishCall(CallSession call)
    {
        foreach (var member in new List<EntityUid>(call.Members.Keys))
            RemoveCallMember(call, member);
    }

    private void RemoveCallMember(CallSession call, EntityUid actor)
    {
        if (!call.Members.Remove(actor, out var projection))
            return;
        var ownsCall = _calls.TryGetValue(actor, out var current) && current == call;
        if (ownsCall)
            _calls.Remove(actor);
        if (projection != null && Exists(projection.Value))
            QueueDel(projection.Value);
        if (Exists(actor))
        {
            if (ownsCall)
                RemComp<SWHolocommSpeakerComponent>(actor);
            PushState(actor);
        }
    }

    private Guid GetCallSessionId(EntityUid actor) =>
        _calls.TryGetValue(actor, out var call) ? call.Id : Guid.Empty;

    private (SWHolocommCall Call, string Peer) GetCallState(EntityUid actor)
    {
        if (!_calls.TryGetValue(actor, out var call))
        {
            foreach (var broadcast in _calls.Values)
                if (broadcast.Broadcast && broadcast.Members.ContainsKey(actor))
                    return (SWHolocommCall.Receiving, Name(broadcast.Owner));
            return (SWHolocommCall.Idle, "");
        }
        if (call.Broadcast)
            return (call.Owner == actor ? SWHolocommCall.Broadcasting : SWHolocommCall.Receiving, Name(call.Owner));
        foreach (var other in call.Members.Keys)
            if (other != actor)
                return (call.Active ? SWHolocommCall.Active : call.Owner == actor ? SWHolocommCall.Outgoing : SWHolocommCall.Incoming, Name(other));
        return (SWHolocommCall.Idle, "");
    }

    private void UpdateCalls(float frameTime)
    {
        if (_calls.Count == 0 || _callTime.CurTime < _nextCallCheck)
            return;
        _nextCallCheck = _callTime.CurTime + TimeSpan.FromSeconds(1);
        foreach (var call in new HashSet<CallSession>(_calls.Values))
        {
            if (_callTime.CurTime >= call.Expires || !CallReachable(call.Owner) || (call.Broadcast && (!IsCommander(call.Owner) || !TryGetFaction(call.Owner, out var ownerFaction) || ownerFaction != call.Faction)))
            {
                FinishCall(call);
                continue;
            }
            if (call.Broadcast && TryGetDevice(call.Owner, out var broadcastDevice) &&
                TryComp<SWHolocommCallConfigComponent>(broadcastDevice, out var broadcastConfig))
                RefreshBroadcastMembers(call, broadcastConfig);
            foreach (var member in new List<EntityUid>(call.Members.Keys))
            {
                if (CallReachable(member) && (!call.Broadcast || (TryGetFaction(member, out var memberFaction) && memberFaction == call.Faction)))
                    continue;
                if (!call.Broadcast) { FinishCall(call); break; }
                RemoveCallMember(call, member);
            }
        }
    }

    private void RefreshBroadcastMembers(CallSession call, SWHolocommCallConfigComponent config)
    {
        if (call.Faction == null)
            return;
        var eligible = new HashSet<EntityUid>();
        foreach (var recipient in FactionSubscribers(call.Faction))
        {
            if (recipient == call.Owner || !CallReachable(recipient) ||
                !TryGetFaction(recipient, out var faction) || faction != call.Faction || !eligible.Add(recipient))
                continue;
            if (call.Members.ContainsKey(recipient))
                continue;
            call.Members.Add(recipient, SpawnProjection(recipient, config));
            PushState(recipient);
        }
        foreach (var recipient in new List<EntityUid>(call.Members.Keys))
            if (recipient != call.Owner && !eligible.Contains(recipient))
                RemoveCallMember(call, recipient);
    }

    private void OnProjectionChatRecipients(ExpandICChatRecipientsEvent args)
    {
        if (_filteredProjectionSpeech != args.Source)
            return;
        List<ICommonSession>? remove = null;
        foreach (var (session, data) in args.Recipients)
        {
            if (!data.Observer || data.Range >= 0)
                continue;
            (remove ??= new List<ICommonSession>()).Add(session);
        }
        if (remove == null) return;
        foreach (var session in remove)
            args.Recipients.Remove(session);
    }

    private void OnCallSpoke(EntityUid actor, SWHolocommSpeakerComponent component, EntitySpokeEvent args)
    {
        if (args.Source != actor || args.Channel != null || args.ObfuscatedMessage != null || !_calls.TryGetValue(actor, out var call) || !call.Active || _callTime.CurTime >= call.Expires || (call.Broadcast && call.Owner != actor) || !CallReachable(actor))
            return;
        if (call.Broadcast)
        {
            if (!IsCommander(actor) || !TryGetFaction(actor, out var faction) || faction != call.Faction || !TryGetDevice(actor, out var source))
                return;
            var recipients = Filter.Empty();
            foreach (var member in FactionSubscribers(faction, passive: true))
            {
                if (member == actor || !CallReceivable(member, source) || !TryGetFaction(member, out var memberFaction) || memberFaction != call.Faction ||
                    !TryComp<ActorComponent>(member, out var recipient))
                    continue;
                recipients.AddPlayer(recipient.PlayerSession);
            }
            if (recipients.Count > 0 && TryGetIdentity(actor, out var mind, out _) && _jobs.MindTryGetJob(mind, out var job))
            {
                var title = Loc.GetString(faction == "EmpireFaction" ? "sw-holocomm-broadcast-empire" : "sw-holocomm-broadcast-republic");
                var color = faction == "EmpireFaction" ? "#FF9991" : "#6FB7FF";
                var wrapped = Loc.GetString("sw-holocomm-broadcast-message",
                    ("color", color), ("title", FormattedMessage.EscapeText(title)),
                    ("job", FormattedMessage.EscapeText(job.LocalizedName)),
                    ("name", FormattedMessage.EscapeText(Name(actor))),
                    ("message", FormattedMessage.EscapeText(args.Message)));
                _callChatManager.ChatMessageToManyFiltered(recipients, ChatChannel.Radio, args.Message, wrapped, actor, false, true, null);
                _callLog.Add(LogType.Chat, LogImpact.Low, $"Holocomm broadcast from {ToPrettyString(actor):user}: {args.Message}");
            }
            return;
        }
        foreach (var (member, projection) in call.Members)
        {
            if (member == actor || projection == null || !CallReachable(member))
                continue;
            var sameMap = Transform(actor).MapID == Transform(projection.Value).MapID;
            var previousProjection = _filteredProjectionSpeech;
            _filteredProjectionSpeech = sameMap ? projection.Value : null;
            try
            {
                _callChat.TrySendInGameICMessage(projection.Value, args.Message, InGameICChatType.Speak,
                    sameMap ? ChatTransmitRange.GhostRangeLimit : ChatTransmitRange.Normal,
                    nameOverride: Name(actor), checkRadioPrefix: false, ignoreActionBlocker: true);
            }
            finally
            {
                _filteredProjectionSpeech = previousProjection;
            }
        }
    }
}

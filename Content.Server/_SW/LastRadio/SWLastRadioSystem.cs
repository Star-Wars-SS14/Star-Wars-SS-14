using System.Linq;
using Content.Server.EUI;
using Content.Server.Chat.Systems;
using Content.Server.Chat.Managers;
using Content.Server.Radio.EntitySystems;
using Content.Server._SW.Holocomm;
using Content.Shared._SW.Holocomm;
using Content.Shared._SW.LastRadio;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Bed.Sleep;
using Content.Shared.Damage.ForceSay;
using Content.Shared.Humanoid;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Players;
using Content.Shared.Players.RateLimiting;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._SW.LastRadio;

public sealed partial class SWLastRadioSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private RadioSystem _radio = default!;
    [Dependency] private SWHolocommSystem _holocomm = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private AudioSystem _audio = default!;

    private static readonly EntProtoId LastRadioAction = "SWActionLastRadio";
    private readonly Dictionary<ICommonSession, SWLastRadioEui> _open = new();
    private readonly Dictionary<EntityUid, Filter> _receivers = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WearingHeadsetComponent, MobStateChangedEvent>(OnStateChanged);
        SubscribeLocalEvent<WearingHeadsetComponent, ComponentInit>(OnHeadsetInit);
        SubscribeLocalEvent<SWLastRadioComponent, SWWearingHeadsetShutdownEvent>(OnHeadsetShutdown);
        SubscribeLocalEvent<SWLastRadioComponent, SWLastRadioActionEvent>(OnAction);
        SubscribeLocalEvent<ActorComponent, HeadsetRadioReceiveRelayEvent>(OnHeadsetReceive);
        SubscribeLocalEvent<ActorComponent, RadioReceiveEvent>(OnRadioReceive);
        SubscribeLocalEvent<PlayerDetachedEvent>(OnDetached);
        SubscribeLocalEvent<SWLastRadioRefreshEvent>(OnRefresh);
    }

    private void OnStateChanged(Entity<WearingHeadsetComponent> ent, ref MobStateChangedEvent args) => Refresh(ent.Owner);

    private void OnHeadsetInit(Entity<WearingHeadsetComponent> ent, ref ComponentInit args)
    {
        // HeadsetSystem assigns Headset after EnsureComp returns.
        QueueLocalEvent(new SWLastRadioRefreshEvent(ent.Owner));
    }

    private void OnRefresh(SWLastRadioRefreshEvent ev)
    {
        if (Exists(ev.Owner))
            Refresh(ev.Owner);
    }

    private sealed class SWLastRadioRefreshEvent(EntityUid owner) : EntityEventArgs
    {
        public readonly EntityUid Owner = owner;
    }

    private void OnHeadsetShutdown(Entity<SWLastRadioComponent> ent, ref SWWearingHeadsetShutdownEvent args) => Remove(ent.Owner);

    private bool CurrentHeadset(EntityUid uid, out EntityUid headset)
    {
        headset = default;
        if (!TryComp<WearingHeadsetComponent>(uid, out var wearing))
            return false;
        headset = wearing.Headset;
        return Exists(headset) && TryComp<HeadsetComponent>(headset, out var comp)
            && comp.Enabled && comp.IsEquipped && Transform(headset).ParentUid == uid;
    }

    private void Refresh(EntityUid uid)
    {
        if (!_mobState.IsCritical(uid) || !_mobState.HasState(uid, MobState.Dead) || !CurrentHeadset(uid, out var headset))
        {
            Remove(uid);
            return;
        }
        var comp = EnsureComp<SWLastRadioComponent>(uid);
        if (comp.Headset != headset)
        {
            Remove(uid);
            comp.Headset = headset;
        }
        if (comp.Action == null)
            _actions.AddAction(uid, ref comp.Action, LastRadioAction);
    }

    private void Remove(EntityUid uid)
    {
        if (!TryComp<SWLastRadioComponent>(uid, out var comp))
            return;
        _actions.RemoveAction(uid, comp.Action);
        if (comp.Action is { } action)
            QueueDel(action);
        comp.Action = null;
        comp.Headset = null;
        foreach (var eui in _open.Values.ToArray())
            if (eui.Source == uid)
                eui.Close();
    }

    private void OnDetached(PlayerDetachedEvent args)
    {
        if (_open.TryGetValue(args.Player, out var eui))
            eui.Close();
    }

    private void OnAction(Entity<SWLastRadioComponent> ent, ref SWLastRadioActionEvent args)
    {
        if (args.Handled || args.Performer != ent.Owner || ent.Comp.Action != args.Action.Owner
            || !TryComp<ActorComponent>(ent, out var actor) || !_mobState.IsCritical(ent)
            || !CurrentHeadset(ent, out var headset) || ent.Comp.Headset != headset
            || !TryComp<EncryptionKeyHolderComponent>(headset, out var keys))
            return;
        string[] channels;
        int[]? frequencies = null;
        List<string> names;
        if (HasComp<SWHolocommComponent>(headset))
        {
            if (!_holocomm.TryGetLastRadioPresets(ent.Owner, headset, out var presets)) return;
            channels = presets.Select(p => p.Id).ToArray();
            frequencies = presets.Select(p => p.Frequency).ToArray();
            names = frequencies.Select(SWHolocommFrequency.Format).ToList();
        }
        else
        {
            channels = keys.Channels.Where(id => !_holocomm.IsProtectedLastRadioChannel(id))
                .Select(id => id.ToString()).OrderBy(id => id).ToArray();
            names = channels.Select(id => ProtoMan.TryIndex<RadioChannelPrototype>(id, out var channel)
                ? channel.LocalizedName : id).ToList();
        }
        if (_open.TryGetValue(actor.PlayerSession, out var old))
            old.Close();
        var eui = new SWLastRadioEui(this, ent.Owner, headset, args.Action.Owner, channels, names, frequencies);
        _open[actor.PlayerSession] = eui;
        _eui.OpenEui(eui, actor.PlayerSession);
        args.Handled = true;
    }

    internal void Forget(SWLastRadioEui eui)
    {
        if (_open.TryGetValue(eui.Player, out var current) && current == eui)
            _open.Remove(eui.Player);
    }

    internal string? Send(SWLastRadioEui eui, int index, string? text)
    {
        var player = eui.Player;
        var uid = eui.Source;
        if (eui.IsShutDown || !_open.TryGetValue(player, out var current) || current != eui
            || player.AttachedEntity != uid || player.ContentData()?.Mind == null || !Exists(uid)
            || !TryComp<SWLastRadioComponent>(uid, out var comp) || comp.Action != eui.Action
            || comp.Headset != eui.Headset || !_mobState.IsCritical(uid) || !_mobState.HasState(uid, MobState.Dead)
            || !CurrentHeadset(uid, out var headset) || headset != eui.Headset)
            return Loc.GetString("sw-last-radio-unavailable");
        if (index < 0 || index >= eui.Channels.Length || !TryComp<EncryptionKeyHolderComponent>(headset, out var keys))
            return Loc.GetString("sw-last-radio-channel-unavailable");
        RadioChannelPrototype? channel = null;
        if (eui.Frequencies is { } frequencies)
        {
            if (index >= frequencies.Length || !_holocomm.IsLastRadioPresetCurrent(uid, headset, eui.Channels[index], frequencies[index]))
                return Loc.GetString("sw-last-radio-channel-unavailable");
        }
        else if (HasComp<SWHolocommComponent>(headset) ||
                 !ProtoMan.TryIndex<RadioChannelPrototype>(eui.Channels[index], out channel) ||
                 _holocomm.IsProtectedLastRadioChannel(channel.ID) || !keys.Channels.Contains(channel.ID))
            return Loc.GetString("sw-last-radio-channel-unavailable");
        text = text?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > SWLastRadioDefaults.MaxMessageLength || text.Any(char.IsControl)
            || text.Contains('\u2028') || text.Contains('\u2029'))
            return Loc.GetString("sw-last-radio-invalid-text");
        if (HasComp<SleepingComponent>(uid))
            return Loc.GetString("sw-last-radio-cannot-speak");
        var alreadyAllowed = HasComp<AllowNextCritSpeechComponent>(uid);
        if (!alreadyAllowed)
            EnsureComp<AllowNextCritSpeechComponent>(uid);
        var canSpeak = _blocker.CanSpeak(uid);
        if (!alreadyAllowed)
            RemComp<AllowNextCritSpeechComponent>(uid);
        if (!canSpeak)
            return Loc.GetString("sw-last-radio-cannot-speak");
        text = _chat.TransformSpeech(uid, text);
        if (string.IsNullOrWhiteSpace(text) || text.Any(char.IsControl)
            || text.Contains('\u2028') || text.Contains('\u2029'))
            return Loc.GetString("sw-last-radio-invalid-text");
        if (!FormattedMessage.ValidMarkup(text))
            return Loc.GetString("sw-last-radio-invalid-markup");
        if (!TryComp<SWLastRadioSoundsComponent>(eui.Action, out var sounds))
            return Loc.GetString("sw-last-radio-unavailable");

        if (_chatManager.HandleRateLimit(player) != RateLimitStatus.Allowed)
            return Loc.GetString("chat-manager-rate-limited");

        var recipients = Filter.Empty();
        _receivers[uid] = recipients;
        bool sent;
        try
        {
            sent = eui.Frequencies is { } tuned
                ? _holocomm.TrySendLastRadio(uid, headset, eui.Channels[index], tuned[index], text)
                : _radio.TrySendRadioMessage(uid, text, channel!, headset, wrapOverride: "sw-last-radio-message-wrap");
        }
        finally
        {
            _receivers.Remove(uid);
        }
        if (!sent)
            return Loc.GetString("sw-last-radio-no-signal");
        SoundSpecifier sound = TryComp<HumanoidProfileComponent>(uid, out var profile) && profile.Sex == Sex.Female
            ? sounds.Female : sounds.Male;
        if (recipients.Count > 0)
            _audio.PlayGlobal(sound, recipients, true, sound.Params);
        eui.Close();
        _mobState.ChangeMobState(uid, MobState.Dead);
        return null;
    }

    private void OnHeadsetReceive(Entity<ActorComponent> ent, ref HeadsetRadioReceiveRelayEvent args)
        => Collect(ent, args.RelayedEvent);
    private void OnRadioReceive(Entity<ActorComponent> ent, ref RadioReceiveEvent args)
        => Collect(ent, args);
    private void Collect(Entity<ActorComponent> ent, RadioReceiveEvent args)
    {
        if (_receivers.TryGetValue(args.MessageSource, out var recipients))
            recipients.AddPlayer(ent.Comp.PlayerSession);
    }
}

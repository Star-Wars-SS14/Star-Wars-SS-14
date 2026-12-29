using System.Linq;
using Content.Server._SW.Economy.PersonalBank;
using Content.Server._SW.QuestBoard;
using Content.Server.Access.Components;
using Content.Server.GameTicking;
using Content.Shared._SW.Economy;
using Content.Shared._SW.PDA;
using Content.Shared._SW.QuestBoard;
using Content.Shared._SW.TaskSystem;
using Content.Shared.Access.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Light.EntitySystems;
using Content.Shared.PDA;
using Content.Shared.Roles;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._SW.PDA;

public sealed partial class SWPdaTerminalSystem : EntitySystem
{
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private UnpoweredFlashlightSystem _flashlight = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SWQuestBoardSystem _questBoard = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IComponentFactory _componentFactory = default!;
    [Dependency] private ServerGameTicker _gameTicker = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const float PushInterval = 1.0f;
    private const string DefaultCurrencyShortName = "₡";
    private float _pushAccumulator;

    private readonly Dictionary<ProtoId<JobPrototype>, (string FactionId, string FactionName)> _jobFactions = new();
    private bool _jobFactionsBuilt;

    private readonly List<SWSpireMonitorRowData> _cachedSpireRows = new();
    private bool _sharedCacheBuilt;
    private GameTick _sharedCacheTick;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);

        Subs.BuiEvents<SWPdaTerminalComponent>(SWPdaUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnOpened);
            subs.Event<SWPdaToggleFlashlightMessage>(OnToggleFlashlight);
            subs.Event<SWPdaEjectBankCardMessage>(OnEjectBankCard);
            subs.Event<SWPdaEjectIdCardMessage>(OnEjectIdCard);
            subs.Event<SWPdaUiBeepMessage>(OnBeep);
            subs.Event<SWPdaTakeQuestMessage>(OnTakeQuest);
            subs.Event<SWPdaLeaveQuestMessage>(OnLeaveQuest);
            subs.Event<SWPdaCompleteQuestMessage>(OnCompleteQuest);
        });

        SubscribeLocalEvent<SWPdaTerminalComponent, EntInsertedIntoContainerMessage>(OnBankSlotChanged);
        SubscribeLocalEvent<SWPdaTerminalComponent, EntRemovedFromContainerMessage>(OnBankSlotRemoved);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        _jobFactions.Clear();
        _jobFactionsBuilt = false;
        InvalidateSharedCache();
    }

    private void InvalidateSharedCache()
    {
        _sharedCacheBuilt = false;
        _cachedSpireRows.Clear();
    }

    private void OnBankSlotChanged(Entity<SWPdaTerminalComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID != PdaComponent.PdaBankSlotId)
            return;

        ent.Comp.BankCardRevision++;
        PushState(ent);
    }

    private void OnBankSlotRemoved(Entity<SWPdaTerminalComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID != PdaComponent.PdaBankSlotId)
            return;

        ent.Comp.BankCardRevision++;
        PushState(ent);
    }

    private void OnOpened(Entity<SWPdaTerminalComponent> ent, ref BoundUIOpenedEvent args)
    {
        InvalidateSharedCache();
        PushState(ent, args.Actor);
    }

    private void OnToggleFlashlight(Entity<SWPdaTerminalComponent> ent, ref SWPdaToggleFlashlightMessage args)
    {
        _flashlight.TryToggleLight(ent.Owner, user: args.Actor);
        PushState(ent, args.Actor);
    }

    private void OnEjectBankCard(Entity<SWPdaTerminalComponent> ent, ref SWPdaEjectBankCardMessage args)
    {
        if (_itemSlots.TryGetSlot(ent.Owner, PdaComponent.PdaBankSlotId, out var slot))
            _itemSlots.TryEjectToHands(ent.Owner, slot, args.Actor);
        PushState(ent, args.Actor);
    }

    private void OnEjectIdCard(Entity<SWPdaTerminalComponent> ent, ref SWPdaEjectIdCardMessage args)
    {
        if (TryComp<PdaComponent>(ent.Owner, out var pda))
            _itemSlots.TryEjectToHands(ent.Owner, pda.IdSlot, args.Actor);
        PushState(ent, args.Actor);
    }

    private void OnBeep(Entity<SWPdaTerminalComponent> ent, ref SWPdaUiBeepMessage args)
        => _audio.PlayPvs(ent.Comp.SelectSound, ent.Owner);

    private void OnTakeQuest(Entity<SWPdaTerminalComponent> ent, ref SWPdaTakeQuestMessage args)
    {
        _questBoard.TakeQuestFromTerminal(args.Actor, args.QuestId);
        InvalidateSharedCache();
        PushState(ent, args.Actor);
    }

    private void OnLeaveQuest(Entity<SWPdaTerminalComponent> ent, ref SWPdaLeaveQuestMessage args)
    {
        _questBoard.LeaveQuestFromTerminal(args.Actor, args.QuestId);
        InvalidateSharedCache();
        PushState(ent, args.Actor);
    }

    private void OnCompleteQuest(Entity<SWPdaTerminalComponent> ent, ref SWPdaCompleteQuestMessage args)
    {
        _questBoard.CompleteQuestFromTerminal(args.Actor, args.QuestId);
        InvalidateSharedCache();
        PushState(ent, args.Actor);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _pushAccumulator += frameTime;
        if (_pushAccumulator < PushInterval)
            return;
        _pushAccumulator = 0f;

        var query = EntityQueryEnumerator<SWPdaTerminalComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            // Only open UIs need a fresh state; avoids enumerating world systems for every PDA.
            if (!_ui.IsUiOpen(uid, SWPdaUiKey.Key))
                continue;

            PushState(new Entity<SWPdaTerminalComponent>(uid, comp));
        }
    }

    private void PushState(Entity<SWPdaTerminalComponent> ent)
        => PushState(ent, GetFirstUiActor(ent.Owner));

    private EntityUid? GetFirstUiActor(EntityUid uid)
    {
        if (!TryComp<UserInterfaceComponent>(uid, out var uiComp))
            return null;

        foreach (var actor in _ui.GetActors((uid, uiComp), SWPdaUiKey.Key))
            return actor;

        return null;
    }

    private void PushState(Entity<SWPdaTerminalComponent> ent, EntityUid? viewer)
    {
        if (!_ui.HasUi(ent.Owner, SWPdaUiKey.Key))
            return;

        var state = new SWPdaBoundUserInterfaceState
        {
            FactionName = Loc.GetString(ent.Comp.FactionName),
            FactionId = ent.Comp.FactionId,
            FactionStyleId = ent.Comp.FactionStyleId,
            FactionColor = ent.Comp.FactionColor.ToHex(),
            FactionSilkColor = ent.Comp.FactionSilkColor.ToHex(),
            ChassisColor = ent.Comp.ChassisColor.ToHex(),
            RoundElapsed = _gameTicker.GetRoundTime(),
            BankCardRevision = ent.Comp.BankCardRevision,
        };

        foreach (var line in ent.Comp.PropagandaLines)
            state.PropagandaLines.Add(Loc.GetString(line));

        if (TryComp<PdaComponent>(ent.Owner, out var pda))
        {
            state.FlashlightEnabled = pda.FlashlightOn;
            state.StationName = pda.StationName;
            state.IdInfo.ActualOwnerName = pda.OwnerName;
            state.IdInfo.StationAlertLevel = pda.StationAlertLevel;
            state.IdInfo.StationAlertColor = pda.StationAlertColor.ToHex();

            if (pda.ContainedId is { } cardUid && TryComp<IdCardComponent>(cardUid, out var idCard))
            {
                state.IdInfo.HasIdCard = true;
                state.IdInfo.IdOwner = idCard.FullName ?? pda.OwnerName ?? Loc.GetString("sw-pda-unknown");
                state.IdInfo.JobTitle = idCard.LocalizedJobTitle ?? string.Empty;
                state.IdInfo.JobIcon = idCard.JobIcon.Id;

                // Card faction resolution follows the fork's documented order:
                // PresetIdCard.JobName first (cards without station record),
                // then IdCard.JobPrototype (cards with station record).
                // Faction lookup uses SWFactionComponent.RelatedJobs.Contains(job)
                // — same pattern as SWFactionSpireSystem.TryMatchFaction.
                var job = TryComp<PresetIdCardComponent>(cardUid, out var preset) && preset.JobName is { } presetJob
                    ? presetJob
                    : idCard.JobPrototype;

                if (job != null && TryMatchFaction(job.Value, out var factionId, out var factionName))
                {
                    state.IdInfo.CardFactionName = factionName;
                    state.IdInfo.CardFactionColor = GetFactionColor(factionId).ToHex();
                    // Only flag mismatch when the chassis declares an explicit faction.
                    var chassisFactionId = ent.Comp.FactionId;
                    state.IdInfo.CardFactionMismatch =
                        !string.IsNullOrEmpty(chassisFactionId) &&
                        !string.Equals(factionId, chassisFactionId, StringComparison.Ordinal);
                }
                else
                {
                    state.IdInfo.CardFactionName = null;
                    state.IdInfo.CardFactionColor = ent.Comp.FactionColor.ToHex();
                    state.IdInfo.CardFactionMismatch = false;
                }
            }
            else
            {
                state.IdInfo.CardFactionName = null;
                state.IdInfo.CardFactionColor = ent.Comp.FactionColor.ToHex();
                state.IdInfo.CardFactionMismatch = false;
            }
        }

        var hasBankCard = false;
        var bankBalance = 0;
        var bankCurrency = DefaultCurrencyShortName;
        var bankCard = _itemSlots.GetItemOrNull(ent.Owner, PdaComponent.PdaBankSlotId);
        if (bankCard is { } bankCardUid &&
            !TerminatingOrDeleted(bankCardUid) &&
            !EntityManager.IsQueuedForDeletion(bankCardUid) &&
            TryComp<SWPersonalBankCardComponent>(bankCardUid, out var bankCardComp) &&
            TryComp<SWPersonalBankAccountComponent>(bankCardComp.Mind, out var account) &&
            account.Card == bankCardUid)
        {
            hasBankCard = true;
            state.HasBankCard = true;
            bankBalance = account.Balance;
            if (_prototype.TryIndex(account.Currency, out var currency))
                bankCurrency = Loc.GetString(currency.ShortName);
        }

        string? boardMarker = null;
        if (viewer is { } actor && _questBoard.TryFindNearbyBoard(actor, out var board))
            boardMarker = board.Comp.BoardPalletFaction;

        EnsureSharedCache();
        state.SpireRows.AddRange(_cachedSpireRows);
        _questBoard.AppendQuestsTo(state.Quests, boardMarker);

        _ui.SetUiState(ent.Owner, SWPdaUiKey.Key, state);
        SendBankBalance(ent, ent.Comp.BankCardRevision, hasBankCard, bankBalance, bankCurrency);
    }

    private void SendBankBalance(Entity<SWPdaTerminalComponent> ent, uint bankCardRevision, bool hasBankCard, int balance, string currencyShortName)
    {
        if (!TryComp<UserInterfaceComponent>(ent.Owner, out var uiComp))
            return;

        foreach (var actor in _ui.GetActors((ent.Owner, uiComp), SWPdaUiKey.Key).ToArray())
        {
            _ui.ServerSendUiMessage(ent.Owner, SWPdaUiKey.Key,
                new SWPdaBankBalanceMessage(bankCardRevision, hasBankCard, balance, currencyShortName), actor);
        }
    }

    /// <summary>
    /// Builds the world-derived parts of the state (spire list) once per tick.
    /// </summary>
    private void EnsureSharedCache()
    {
        var tick = _timing.CurTick;
        if (_sharedCacheBuilt && _sharedCacheTick == tick)
            return;

        _sharedCacheBuilt = true;
        _sharedCacheTick = tick;
        _cachedSpireRows.Clear();

        var spires = EntityQueryEnumerator<SWFactionSpireComponent>();
        while (spires.MoveNext(out var spireUid, out var spire))
        {
            var isNeutral = spire.OwnerFaction == string.Empty;
            _cachedSpireRows.Add(new SWSpireMonitorRowData
            {
                SpireName = MetaData(spireUid).EntityName ?? string.Empty,
                OwnerFaction = spire.OwnerFaction,
                OwnerName = isNeutral ? Loc.GetString("sw-spire-neutral") : NameOf(spire.OwnerFaction),
                CapturingName = spire.CapturingFaction == string.Empty ? string.Empty : NameOf(spire.CapturingFaction),
                IsCapturing = spire.IsCapturing,
                CaptureProgress = spire.CaptureProgress,
                PayoutProgress = spire.PayoutProgress,
                CaptureRemainingSeconds = spire.IsCapturing ? spire.CaptureTime * (1f - spire.CaptureProgress) : 0f,
                PayoutRemainingSeconds = !isNeutral ? spire.PayoutInterval * (1f - spire.PayoutProgress) : 0f,
            });
        }
    }

    /// <summary>
    /// Resolves the faction for a given job, following the same pattern as SWFactionSpireSystem.TryMatchFaction.
    /// </summary>
    private bool TryMatchFaction(ProtoId<JobPrototype> job, out string factionId, out string factionName)
    {
        EnsureJobFactions();
        if (_jobFactions.TryGetValue(job, out var match))
        {
            factionId = match.FactionId;
            factionName = match.FactionName;
            return true;
        }

        factionId = string.Empty;
        factionName = string.Empty;
        return false;
    }

    private void EnsureJobFactions()
    {
        if (_jobFactionsBuilt)
            return;

        _jobFactions.Clear();
        foreach (var proto in _prototype.EnumeratePrototypes<EntityPrototype>())
        {
            if (!proto.TryGetComponent<SWFactionComponent>(out var faction, _componentFactory))
                continue;

            foreach (var job in faction.RelatedJobs)
            {
                if (!_jobFactions.ContainsKey(job))
                    _jobFactions[job] = (proto.ID, faction.Name);
            }
        }

        _jobFactionsBuilt = true;
    }

    private Color GetFactionColor(string factionId)
    {
        if (_prototype.TryIndex<EntityPrototype>(factionId, out var proto) &&
            proto.TryGetComponent<SWFactionComponent>(out var faction, _componentFactory))
        {
            return faction.SpireGlowColor;
        }
        return Color.White;
    }

    private string NameOf(string factionId)
    {
        if (_prototype.TryIndex<EntityPrototype>(factionId, out var proto) &&
            proto.TryGetComponent<SWFactionComponent>(out var faction, _componentFactory))
            return faction.Name;
        return factionId;
    }
}

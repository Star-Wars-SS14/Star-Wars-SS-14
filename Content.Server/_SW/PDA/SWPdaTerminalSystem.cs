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
using Robust.Shared.Prototypes;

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

    private const float PushInterval = 1.0f;
    private float _pushAccumulator;

    public override void Initialize()
    {
        base.Initialize();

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
    }

    private void OnOpened(Entity<SWPdaTerminalComponent> ent, ref BoundUIOpenedEvent args) => PushState(ent);

    private void OnToggleFlashlight(Entity<SWPdaTerminalComponent> ent, ref SWPdaToggleFlashlightMessage args)
    {
        _flashlight.TryToggleLight(ent.Owner, user: args.Actor);
        PushState(ent);
    }

    private void OnEjectBankCard(Entity<SWPdaTerminalComponent> ent, ref SWPdaEjectBankCardMessage args)
    {
        if (_itemSlots.TryGetSlot(ent.Owner, PdaComponent.PdaBankSlotId, out var slot))
            _itemSlots.TryEjectToHands(ent.Owner, slot, args.Actor);
        PushState(ent);
    }

    private void OnEjectIdCard(Entity<SWPdaTerminalComponent> ent, ref SWPdaEjectIdCardMessage args)
    {
        if (TryComp<PdaComponent>(ent.Owner, out var pda))
            _itemSlots.TryEjectToHands(ent.Owner, pda.IdSlot, args.Actor);
        PushState(ent);
    }

    private void OnBeep(Entity<SWPdaTerminalComponent> ent, ref SWPdaUiBeepMessage args)
        => _audio.PlayPvs(ent.Comp.SelectSound, ent.Owner);

    private void OnTakeQuest(Entity<SWPdaTerminalComponent> ent, ref SWPdaTakeQuestMessage args)
    {
        _questBoard.TakeQuestFromTerminal(args.Actor, args.QuestId);
        PushState(ent);
    }

    private void OnLeaveQuest(Entity<SWPdaTerminalComponent> ent, ref SWPdaLeaveQuestMessage args)
    {
        _questBoard.LeaveQuestFromTerminal(args.Actor, args.QuestId);
        PushState(ent);
    }

    private void OnCompleteQuest(Entity<SWPdaTerminalComponent> ent, ref SWPdaCompleteQuestMessage args)
    {
        _questBoard.CompleteQuestFromTerminal(args.Actor, args.QuestId);
        PushState(ent);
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
            PushState(new Entity<SWPdaTerminalComponent>(uid, comp));
    }

    private void PushState(Entity<SWPdaTerminalComponent> ent)
    {
        if (!_ui.HasUi(ent.Owner, SWPdaUiKey.Key))
            return;

        var state = new SWPdaBoundUserInterfaceState
        {
            FactionName = Loc.GetString(ent.Comp.FactionName),
            FactionId = ent.Comp.FactionId,
            FactionColor = ent.Comp.FactionColor.ToHex(),
            ChassisColor = ent.Comp.ChassisColor.ToHex(),
            RoundElapsed = _gameTicker.RoundDuration(),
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

        var bankCard = _itemSlots.GetItemOrNull(ent.Owner, PdaComponent.PdaBankSlotId);
        if (bankCard != null &&
            TryComp<SWPersonalBankCardComponent>(bankCard.Value, out var bankCardComp) &&
            TryComp<SWPersonalBankAccountComponent>(bankCardComp.Mind, out var account))
        {
            state.HasBankCard = true;
            if (_prototype.TryIndex(account.Currency, out var currency) && currency != null)
                state.CurrencyShortName = Loc.GetString(currency.ShortName);
        }

        var spires = EntityQueryEnumerator<SWFactionSpireComponent>();
        while (spires.MoveNext(out var spireUid, out var spire))
        {
            var isNeutral = spire.OwnerFaction == string.Empty;
            state.SpireRows.Add(new SWSpireMonitorRowData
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

        var boards = EntityQueryEnumerator<SWQuestBoardComponent>();
        while (boards.MoveNext(out _, out var board))
            state.Quests.AddRange(board.Quests);

        _ui.SetUiState(ent.Owner, SWPdaUiKey.Key, state);
    }

    /// <summary>
    /// Resolves the faction for a given job, following the same pattern as SWFactionSpireSystem.TryMatchFaction.
    /// </summary>
    private bool TryMatchFaction(ProtoId<JobPrototype> job, out string factionId, out string factionName)
    {
        factionId = string.Empty;
        factionName = string.Empty;
        foreach (var proto in _prototype.EnumeratePrototypes<EntityPrototype>())
        {
            if (!proto.TryGetComponent<SWFactionComponent>(out var faction, _componentFactory))
                continue;
            if (!faction.RelatedJobs.Contains(job))
                continue;

            factionId = proto.ID;
            factionName = faction.Name;
            return true;
        }
        return false;
    }

    private Color GetFactionColor(string factionId)
    {
        if (_prototype.TryIndex<EntityPrototype>(factionId, out var proto) &&
            proto.TryGetComponent<SWFactionComponent>(out var faction, _componentFactory) &&
            faction != null)
        {
            return faction.SpireGlowColor;
        }
        return Color.White;
    }

    private string NameOf(string factionId)
    {
        if (_prototype.TryIndex<EntityPrototype>(factionId, out var proto) &&
            proto.TryGetComponent<SWFactionComponent>(out var faction, _componentFactory) &&
            faction != null)
            return faction.Name;
        return factionId;
    }
}

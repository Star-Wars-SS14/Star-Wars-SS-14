using Content.Server._SW.TransferSystem;
using Content.Server.GameTicking;
using Content.Shared._SW.QuestBoard;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.PDA;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Content.Server._SW.QuestBoard;

public sealed partial class SWQuestBoardSystem : EntitySystem
{
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private AccessReaderSystem _accessReader = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ServerGameTicker _gameTicker = default!;

    private List<SWQuestRecord> _quests = new();
    private readonly Dictionary<int, SWBoardQuestPrototype> _questPrototypes = new();
    private int _nextId = 1;
    private float _pollTimer;

    // Last progress sent to each board UI, keyed by board and quest, so polling only
    // refreshes when a board's own pallet count changes.
    private readonly Dictionary<(EntityUid Board, int QuestId), int> _pushedBoardProgress = new();

    // Map the quest pool was seeded for; a different map means a new round.
    private EntityUid? _seededMapUid;
    private bool _seeded;

    private Dictionary<EntityUid, TimeSpan> _lastCreate = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWQuestBoardComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<SWQuestBoardComponent, BoundUIOpenedEvent>(OnOpened);
        SubscribeLocalEvent<SWQuestBoardComponent, SWQuestCreateMessage>(OnCreate);
        SubscribeLocalEvent<SWQuestBoardComponent, SWQuestTakeMessage>(OnTake);
        SubscribeLocalEvent<SWQuestBoardComponent, SWQuestLeaveMessage>(OnLeave);
        SubscribeLocalEvent<SWQuestBoardComponent, SWQuestCloseMessage>(OnClose);
        SubscribeLocalEvent<SWQuestBoardComponent, SWQuestCommentMessage>(OnComment);
        SubscribeLocalEvent<SWQuestBoardComponent, SWQuestCompleteMessage>(OnComplete);
        SubscribeLocalEvent<SWQuestBoardComponent, SWQuestSelectMessage>(OnSelect);
        SubscribeLocalEvent<SWQuestBoardComponent, SWQuestUiBeepMessage>(OnUiBeep);
    }

    private void Beep(Entity<SWQuestBoardComponent> ent) => _audio.PlayPvs(ent.Comp.BeepSound, ent);
    private void Buzz(Entity<SWQuestBoardComponent> ent, EntityUid actor) => _audio.PlayPvs(ent.Comp.BuzzSound, actor);

    // Elapsed time since the round started, for the quest journal stamps.
    private TimeSpan RoundTime() => _gameTicker.RoundDuration();

    // Journal entry stamped with the round time.
    private SWQuestComment MakeLog(SWQuestCommentKind kind)
    {
        return new SWQuestComment { Kind = kind, RoundTime = RoundTime() };
    }

    private void OnMapInit(Entity<SWQuestBoardComponent> ent, ref MapInitEvent args)
    {
        // A fresh map means a fresh round: wipe the persistent quest pool and re-seed.
        var mapUid = Transform(ent).MapUid;
        if (!_seeded || _seededMapUid != mapUid)
        {
            _seededMapUid = mapUid;
            _quests.Clear();
            _questPrototypes.Clear();
            _nextId = 1;
            _lastCreate.Clear();
            _pushedBoardProgress.Clear();
            _seeded = true;
            var starters = SelectStarters(ent.Comp);

            foreach (var starterId in starters)
            {
                if (!_prototype.TryIndex(starterId, out SWBoardQuestPrototype? starter))
                    continue;

                var needed = starter.Needed;
                var reward = starter.CashReward;
                if (starter.Batches.Count > 0)
                {
                    var batches = starter.Batches.Where(batch => batch.Key > 0 && batch.Value > 0).ToArray();
                    if (batches.Length == 0)
                        continue;

                    var batch = batches[_random.Next(batches.Length)];
                    needed = batch.Key;
                    reward = batch.Value;
                }

                var giver = Loc.GetString(starter.Giver);
                var contact = string.IsNullOrEmpty(starter.Contact) ? giver : Loc.GetString(starter.Contact);
                var record = new SWQuestRecord
                {
                    Id = _nextId++,
                    Title = Loc.GetString(starter.Title),
                    Description = Loc.GetString(starter.Description, ("needed", needed)),
                    Reward = Loc.GetString("sw-board-quest-reward-cash", ("amount", reward)),
                    Contact = contact,
                    Giver = giver,
                    GiverIcon = starter.GiverIcon,
                    IsServerQuest = true,
                    ItemProto = starter.ItemProto,
                    Needed = needed,
                    CashProto = starter.CashProto,
                    CashReward = reward,
                };
                record.Comments.Add(MakeLog(SWQuestCommentKind.Created));
                _quests.Add(record);
                _questPrototypes.Add(record.Id, starter);
            }
        }
        RefreshAll();
    }

    private List<ProtoId<SWBoardQuestPrototype>> SelectStarters(SWQuestBoardComponent board)
    {
        var starters = new List<ProtoId<SWBoardQuestPrototype>>(board.Starters);
        var selected = new HashSet<ProtoId<SWBoardQuestPrototype>>(starters);
        if (board.MaxStartersPerPool <= 0)
            return starters;

        foreach (var pool in board.StarterPools)
        {
            var candidates = pool.Distinct().Where(id => !selected.Contains(id)).ToList();
            var limit = Math.Min(board.MaxStartersPerPool, candidates.Count);
            if (limit == 0)
                continue;

            var count = _random.Next(1, limit + 1);
            for (var i = 0; i < count; i++)
            {
                var index = _random.Next(candidates.Count);
                var id = candidates[index];
                starters.Add(id);
                selected.Add(id);
                candidates.RemoveAt(index);
            }
        }

        return starters;
    }

    private void OnOpened(Entity<SWQuestBoardComponent> ent, ref BoundUIOpenedEvent args)
    {
        Beep(ent);
        Push(ent);
    }

    private bool TryGetCard(EntityUid actor, out IdCardComponent card)
    {
        card = null!;
        if (!_accessReader.FindAccessItemsInventory(actor, out var items))
            return false;
        foreach (var item in items)
        {
            if (TryComp<IdCardComponent>(item, out var idCard)) { card = idCard; return true; }
            if (TryComp<PdaComponent>(item, out var pda) && pda.ContainedId != null && TryComp(pda.ContainedId, out idCard))
            { card = idCard; return true; }
        }
        return false;
    }

    private static string FormatIdentity(IdCardComponent card)
    {
        var job = string.IsNullOrEmpty(card.LocalizedJobTitle) ? "" : $", {card.LocalizedJobTitle}";
        return $"{card.FullName}{job}";
    }

    // A single collection is used for both live progress and turn-in.
    private Dictionary<EntityUid, int> ItemsOnBoardPallets(SWQuestRecord quest, string marker)
    {
        var result = new Dictionary<EntityUid, int>();
        if (string.IsNullOrEmpty(marker) || !_questPrototypes.TryGetValue(quest.Id, out var prototype))
            return result;

        var pallets = EntityQueryEnumerator<SWTransferPalletComponent>();
        while (pallets.MoveNext(out var palletUid, out var pallet))
        {
            if (pallet.OwnerFaction != marker)
                continue;

            foreach (var item in _lookup.GetEntitiesIntersecting(palletUid, LookupFlags.Dynamic | LookupFlags.Sundries))
            {
                if (result.ContainsKey(item) || TerminatingOrDeleted(item) || EntityManager.IsQueuedForDeletion(item)
                    || _containers.IsEntityOrParentInContainer(item))
                    continue;

                TryComp<StackComponent>(item, out var stack);
                if (stack != null && (stack.Unlimited || stack.Count <= 0))
                    continue;

                if (prototype.RequireDead)
                {
                    if (!TryComp<MobStateComponent>(item, out var state) || state.CurrentState != MobState.Dead)
                        continue;
                }
                else if (TryComp<MobStateComponent>(item, out var state) && state.CurrentState == MobState.Alive)
                    continue;

                if (prototype.StackType is { } stackType)
                {
                    if (stack == null || stack.StackTypeId != stackType)
                        continue;
                    result.Add(item, stack.Count);
                }
                else if (TryPrototype(item, out var entityPrototype) && entityPrototype != null
                         && (entityPrototype.ID == prototype.ItemProto.Id
                             || prototype.AdditionalItems.Any(id => id.Id == entityPrototype.ID)))
                {
                    result.Add(item, 1);
                }
            }
        }
        return result;
    }

    private int CountItemsOnBoardPallets(SWQuestRecord quest, string marker)
    {
        var count = 0;
        foreach (var amount in ItemsOnBoardPallets(quest, marker).Values)
        {
            count += Math.Min(amount, quest.Needed - count);
            if (count >= quest.Needed)
                break;
        }
        return count;
    }

    private static SWQuestRecord CloneQuest(SWQuestRecord quest)
    {
        return new SWQuestRecord
        {
            Id = quest.Id,
            Title = quest.Title,
            Description = quest.Description,
            Giver = quest.Giver,
            GiverIcon = quest.GiverIcon,
            Reward = quest.Reward,
            Contact = quest.Contact,
            Closed = quest.Closed,
            IsServerQuest = quest.IsServerQuest,
            Progress = quest.Progress,
            Collected = quest.Collected,
            GiverNetEntity = quest.GiverNetEntity,
            Takers = new List<string>(quest.Takers),
            TakerIcons = new List<string>(quest.TakerIcons),
            TakersNetEntities = new List<NetEntity>(quest.TakersNetEntities),
            Comments = new List<SWQuestComment>(quest.Comments),
            ItemProto = quest.ItemProto,
            Needed = quest.Needed,
            CashProto = quest.CashProto,
            CashReward = quest.CashReward,
        };
    }

    // Per-board snapshots carry progress for that board's pallet marker only.
    private List<SWQuestRecord> BuildQuestSnapshots(string? boardMarker)
    {
        var result = new List<SWQuestRecord>(_quests.Count);
        foreach (var quest in _quests)
        {
            var copy = CloneQuest(quest);
            if (copy.IsServerQuest && !copy.Closed && copy.Needed > 0)
            {
                copy.Collected = string.IsNullOrEmpty(boardMarker)
                    ? 0
                    : CountItemsOnBoardPallets(copy, boardMarker);
                copy.Progress = (float) copy.Collected / copy.Needed;
            }
            result.Add(copy);
        }
        return result;
    }

    private bool HasBoardProgressChanged()
    {
        var counts = new Dictionary<(string Marker, int QuestId), int>();
        var boards = EntityQueryEnumerator<SWQuestBoardComponent>();
        while (boards.MoveNext(out var boardUid, out var board))
        {
            var marker = board.BoardPalletFaction;
            foreach (var quest in _quests)
            {
                if (!quest.IsServerQuest || quest.Closed || string.IsNullOrEmpty(quest.ItemProto) || quest.Needed <= 0)
                    continue;

                var key = (marker, quest.Id);
                if (!counts.TryGetValue(key, out var live))
                {
                    live = CountItemsOnBoardPallets(quest, marker);
                    counts[key] = live;
                }

                var previous = _pushedBoardProgress.GetValueOrDefault((boardUid, quest.Id));
                if (live != previous)
                    return true;
            }
        }
        return false;
    }

    // Keep live progress fresh while items sit on pallets.
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _pollTimer += frameTime;
        if (_pollTimer < 1f) return;
        _pollTimer = 0f;

        if (HasBoardProgressChanged())
            RefreshAll();
    }

    private void OnCreate(Entity<SWQuestBoardComponent> ent, ref SWQuestCreateMessage msg)
    {
        var actor = msg.Actor;
        if (!TryGetCard(actor, out var card))
        {
            _popup.PopupEntity(Loc.GetString("sw-quest-board-no-id"), actor, actor);
            Buzz(ent, actor);
            return;
        }

        if (_lastCreate.TryGetValue(actor, out var last) && (_timing.CurTime - last).TotalSeconds < ent.Comp.CreateCooldown)
            return;
        if (_quests.Count(quest => !quest.Closed) >= ent.Comp.MaxQuests) return;

        string Trim(string value) => (value ?? "").Trim();
        var title = Trim(msg.Title); var description = Trim(msg.Description);
        var reward = Trim(msg.Reward); var contact = Trim(msg.Contact);
        if (title.Length == 0 || description.Length == 0) return;
        if (description.Length > ent.Comp.MaxLength || reward.Length > ent.Comp.MaxLength || contact.Length > ent.Comp.MaxLength) return;

        _lastCreate[actor] = _timing.CurTime;
        var giver = FormatIdentity(card);
        var record = new SWQuestRecord
        {
            Id = _nextId++,
            Title = title, Description = description, Reward = reward, Contact = contact,
            Giver = giver, GiverIcon = card.JobIcon, GiverNetEntity = GetNetEntity(actor),
        };
        record.Comments.Add(MakeLog(SWQuestCommentKind.Created));
        _quests.Add(record);

        AnnounceNewQuest(title, giver);
        RefreshAll();
        _audio.PlayPvs(ent.Comp.NewTaskSound, ent);
    }

    private void OnTake(Entity<SWQuestBoardComponent> ent, ref SWQuestTakeMessage msg)
    {
        var actor = msg.Actor; var questId = msg.Id;
        var takerNetEntity = GetNetEntity(actor);
        if (!TryGetCard(actor, out var card))
        {
            _popup.PopupEntity(Loc.GetString("sw-quest-board-no-id"), actor, actor);
            Buzz(ent, actor);
            return;
        }
        var quest = _quests.FirstOrDefault(record => record.Id == questId);
        if (quest == null || quest.Closed || quest.GiverNetEntity == takerNetEntity || quest.TakersNetEntities.Contains(takerNetEntity)) return;
        quest.TakersNetEntities.Add(takerNetEntity);
        quest.Takers.Add(FormatIdentity(card));
        quest.TakerIcons.Add(card.JobIcon);
        RefreshAll();
        Beep(ent);
    }

    private void OnLeave(Entity<SWQuestBoardComponent> ent, ref SWQuestLeaveMessage msg)
    {
        var actor = msg.Actor; var questId = msg.Id;
        var takerNetEntity = GetNetEntity(actor);
        var quest = _quests.FirstOrDefault(record => record.Id == questId);
        if (quest == null) return;
        var index = quest.TakersNetEntities.IndexOf(takerNetEntity);
        if (index < 0) return;
        quest.TakersNetEntities.RemoveAt(index);
        quest.Takers.RemoveAt(index);
        if (index < quest.TakerIcons.Count) quest.TakerIcons.RemoveAt(index);
        RefreshAll();
        Beep(ent);
    }

    private void OnClose(Entity<SWQuestBoardComponent> ent, ref SWQuestCloseMessage msg)
    {
        var actor = msg.Actor; var questId = msg.Id;
        var quest = _quests.FirstOrDefault(record => record.Id == questId);
        if (quest == null || quest.Closed || quest.GiverNetEntity != GetNetEntity(actor)) return;
        quest.Closed = true;
        quest.Comments.Add(MakeLog(SWQuestCommentKind.Closed));
        RefreshAll();
        _audio.PlayPvs(ent.Comp.TaskCompleteSound, ent);
    }

    private void OnComment(Entity<SWQuestBoardComponent> ent, ref SWQuestCommentMessage msg)
    {
        var actor = msg.Actor; var questId = msg.Id;
        if (!TryGetCard(actor, out var card))
        {
            _popup.PopupEntity(Loc.GetString("sw-quest-board-no-id"), actor, actor);
            Buzz(ent, actor);
            return;
        }
        var text = (msg.Text ?? "").Trim();
        if (text.Length == 0 || text.Length > ent.Comp.MaxLength) return;
        var quest = _quests.FirstOrDefault(record => record.Id == questId);
        if (quest == null) return;
        quest.Comments.Add(new SWQuestComment
        {
            Kind = SWQuestCommentKind.Comment,
            Name = FormatIdentity(card),
            Icon = card.JobIcon,
            Text = text,
            RoundTime = RoundTime(),
        });
        RefreshAll();
        Beep(ent);
    }

    // Button-driven completion: only a registered taker may hand in a server quest.
    private void OnComplete(Entity<SWQuestBoardComponent> ent, ref SWQuestCompleteMessage msg)
    {
        var actor = msg.Actor; var questId = msg.Id;
        if (!TryGetCard(actor, out var card))
        {
            _popup.PopupEntity(Loc.GetString("sw-quest-board-no-id"), actor, actor);
            Buzz(ent, actor);
            return;
        }
        var quest = _quests.FirstOrDefault(record => record.Id == questId);
        if (quest == null || quest.Closed || !quest.IsServerQuest || string.IsNullOrEmpty(quest.ItemProto)) return;

        if (!quest.TakersNetEntities.Contains(GetNetEntity(actor)))
        {
            _popup.PopupEntity(Loc.GetString("sw-board-not-taker"), actor, actor);
            return;
        }

        if (quest.Needed <= 0 || !_questPrototypes.TryGetValue(quest.Id, out var prototype))
            return;

        var items = ItemsOnBoardPallets(quest, ent.Comp.BoardPalletFaction);
        var available = 0;
        foreach (var amount in items.Values)
        {
            available += Math.Min(amount, quest.Needed - available);
            if (available >= quest.Needed)
                break;
        }
        if (available < quest.Needed)
            return;

        var remaining = quest.Needed;
        foreach (var (item, amount) in items)
        {
            var consume = Math.Min(amount, remaining);
            if (prototype.StackType != null && TryComp<StackComponent>(item, out var stack))
                _stack.ReduceCount((item, stack), consume);
            else
                QueueDel(item);
            remaining -= consume;
            if (remaining == 0)
                break;
        }

        quest.Collected = quest.Needed;
        quest.Progress = 1f;
        quest.Closed = true;
        quest.Comments.Add(MakeLog(SWQuestCommentKind.Closed));

        if (!string.IsNullOrEmpty(quest.CashProto))
        {
            var cash = Spawn(quest.CashProto, Transform(ent).Coordinates);
            if (TryComp<StackComponent>(cash, out var stack))
                _stack.SetCount(cash, quest.CashReward, stack);
        }

        RefreshAll();
        _audio.PlayPvs(ent.Comp.TaskCompleteSound, ent);
    }

    private void OnSelect(Entity<SWQuestBoardComponent> ent, ref SWQuestSelectMessage msg) => Beep(ent);
    private void OnUiBeep(Entity<SWQuestBoardComponent> ent, ref SWQuestUiBeepMessage msg) => Beep(ent);

    // Admin moderation: drop a quest entirely (e.g. rule-breaking posts).
    public bool RemoveQuest(int questId)
    {
        var quest = _quests.FirstOrDefault(record => record.Id == questId);
        if (quest == null) return false;
        _quests.Remove(quest);
        _questPrototypes.Remove(quest.Id);
        RefreshAll();
        return true;
    }

    private void RefreshAll()
    {
        var active = _quests.Any(quest => !quest.Closed && !quest.IsServerQuest);
        var query = EntityQueryEnumerator<SWQuestBoardComponent>();
        while (query.MoveNext(out var uid, out var component))
        {
            component.Quests = _quests;
            Dirty(uid, component);
            _appearance.SetData(uid, SWQuestBoardVisuals.HasActive, active);
            Push((uid, component));
        }
    }

    private void Push(Entity<SWQuestBoardComponent> ent)
    {
        var snapshot = BuildQuestSnapshots(ent.Comp.BoardPalletFaction);
        foreach (var record in snapshot)
        {
            if (record.IsServerQuest && !record.Closed)
                _pushedBoardProgress[(ent.Owner, record.Id)] = record.Collected;
        }

        _ui.SetUiState(ent.Owner, SWQuestBoardUiKey.Key, new SWQuestBoardState(snapshot));
    }

    // TODO: replace with the fork's native server-announce call (from announceui handler).
    private void AnnounceNewQuest(string title, string giver)
    {
    }
}

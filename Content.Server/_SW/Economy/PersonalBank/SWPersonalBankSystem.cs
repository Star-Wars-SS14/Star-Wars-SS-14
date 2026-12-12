using System.Numerics;
using Content.Server.Power.EntitySystems;
using Content.Shared._SW.Economy.PersonalBank;
using Content.Shared._SW.Economy.Prototypes;
using Content.Shared.ActionBlocker;
using Content.Shared.Cargo.Components;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Power;
using Content.Shared.Stacks;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.Economy.PersonalBank;

public sealed class SWPersonalBankSystem : EntitySystem
{
    [Dependency] private readonly UserInterfaceSystem _ui = default!;
    [Dependency] private readonly SharedMindSystem _minds = default!;
    [Dependency] private readonly MobStateSystem _mobs = default!;
    [Dependency] private readonly ActionBlockerSystem _blocker = default!;
    [Dependency] private readonly SharedInteractionSystem _interaction = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedStackSystem _stacks = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SharedContainerSystem _containers = default!;
    private sealed class Subscription(EntityUid terminal, Guid id)
    {
        public EntityUid Terminal = terminal;
        public Guid Id = id;
        public int LastSequence;
    }

    private readonly Dictionary<EntityUid, Subscription> _subscriptions = new();
    private static readonly ProtoId<SWCurrencyPrototype> Currency = "SWEmpireCreditCurrency";

    public override void Initialize()
    {
        base.Initialize();
        Subs.BuiEvents<SWPersonalBankTerminalComponent>(SWPersonalBankUiKey.Key, subs =>
        {
            subs.Event<SWPersonalBankOpen>(OnOpen);
            subs.Event<SWPersonalBankDeposit>(OnDeposit);
            subs.Event<SWPersonalBankWithdraw>(OnWithdraw);
        });
        SubscribeLocalEvent<SWPersonalBankTerminalComponent, BoundUIClosedEvent>(OnClose);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRestart);
    }

    private void OnRestart(RoundRestartCleanupEvent ev)
    {
        _subscriptions.Clear();
        var accounts = EntityQueryEnumerator<SWPersonalBankAccountComponent>();
        while (accounts.MoveNext(out _, out var account))
            account.Balance = 0;
    }

    private void OnClose(Entity<SWPersonalBankTerminalComponent> ent, ref BoundUIClosedEvent args)
    {
        if (Equals(args.UiKey, SWPersonalBankUiKey.Key) &&
            _subscriptions.TryGetValue(args.Actor, out var subscription) && subscription.Terminal == ent.Owner)
            _subscriptions.Remove(args.Actor);
    }

    private bool TryAccount(EntityUid terminal, EntityUid actor, out SWPersonalBankAccountComponent account)
    {
        account = default!;
        if (TerminatingOrDeleted(terminal) || TerminatingOrDeleted(actor) ||
            !_ui.IsUiOpen(terminal, SWPersonalBankUiKey.Key, actor) ||
            !this.IsPowered(terminal, EntityManager) || !_blocker.CanInteract(actor, terminal) ||
            !_interaction.InRangeUnobstructed(actor, terminal) || HasComp<GhostComponent>(actor) ||
            !_mobs.IsAlive(actor) || !TryComp<ActorComponent>(actor, out var player) ||
            player.PlayerSession.AttachedEntity != actor ||
            !_minds.TryGetMind(actor, out var mind, out var mindComp) || mindComp.OwnedEntity != actor ||
            mindComp.VisitingEntity != null || mindComp.UserId != player.PlayerSession.UserId ||
            !_minds.TryGetMind(player.PlayerSession.UserId, out var current) || current.Value.Owner != mind)
            return false;
        account = EnsureComp<SWPersonalBankAccountComponent>(mind);
        return true;
    }

    private void OnOpen(Entity<SWPersonalBankTerminalComponent> ent, ref SWPersonalBankOpen args)
    {
        if (args.Subscription == Guid.Empty || !_ui.IsUiOpen(ent.Owner, SWPersonalBankUiKey.Key, args.Actor))
            return;

        if (_subscriptions.TryGetValue(args.Actor, out var active))
        {
            if (active.Terminal == ent.Owner)
            {
                // Repeated open is a snapshot request, never a sequence reset.
                if (active.Id != args.Subscription)
                    return;
                if (TryAccount(ent.Owner, args.Actor, out var existing))
                    Reply(ent.Owner, args.Actor, existing, SWPersonalBankResult.Ready);
                else
                    SendUnavailable(ent.Owner, args.Actor, args.Subscription);
                return;
            }

            if (_ui.IsUiOpen(active.Terminal, SWPersonalBankUiKey.Key, args.Actor))
                _ui.CloseUi(active.Terminal, SWPersonalBankUiKey.Key, args.Actor);
            _subscriptions.Remove(args.Actor);
        }
        if (!TryAccount(ent.Owner, args.Actor, out var account))
        {
            SendUnavailable(ent.Owner, args.Actor, args.Subscription);
            return;
        }
        _subscriptions[args.Actor] = new Subscription(ent.Owner, args.Subscription);
        Reply(ent.Owner, args.Actor, account, SWPersonalBankResult.Ready);
    }

    private void OnDeposit(Entity<SWPersonalBankTerminalComponent> ent, ref SWPersonalBankDeposit args)
    {
        if (!Valid(ent.Owner, args.Actor, args.Subscription, args.Sequence, out var account))
            return;
        var result = SWPersonalBankResult.InvalidDeposit;
        var cashProto = _prototypes.Index<EntityPrototype>(_prototypes.Index(Currency).CashEntity);
        cashProto.TryGetComponent<StackComponent>(out var cashStack, EntityManager.ComponentFactory);
        if (_hands.GetActiveItem(args.Actor) is { } item && !TerminatingOrDeleted(item) &&
            !EntityManager.IsQueuedForDeletion(item) &&
            HasComp<ItemComponent>(item) && HasComp<CashComponent>(item) &&
            TryComp<StackComponent>(item, out var stack) && !stack.Unlimited && stack.Count > 0 &&
            cashStack != null && stack.StackTypeId == cashStack.StackTypeId &&
            account.Balance <= int.MaxValue - stack.Count)
        {
            var amount = stack.Count;
            if (_stacks.TryUse((item, stack), amount) && stack.Count == 0)
            {
                account.Balance += amount;
                result = SWPersonalBankResult.Deposited;
            }
        }
        Reply(ent.Owner, args.Actor, account, result);
    }

    private void OnWithdraw(Entity<SWPersonalBankTerminalComponent> ent, ref SWPersonalBankWithdraw args)
    {
        if (!Valid(ent.Owner, args.Actor, args.Subscription, args.Sequence, out var account))
            return;
        var result = SWPersonalBankResult.InvalidAmount;
        var cash = _prototypes.Index(Currency).CashEntity;
        if (args.Amount > 0 && args.Amount <= account.Balance && args.Amount <= _stacks.GetMaxCount(cash))
        {
            // Prepare in nullspace so the initial one-credit entity cannot merge before its count is set.
            var item = Spawn(cash, MapCoordinates.Nullspace);
            var delivered = false;
            try
            {
                var target = Transform(ent).Coordinates;
                var targetMap = Transform(ent).MapID;
                var targetPosition = _transform.GetWorldPosition(ent);
                if (targetMap != MapId.Nullspace && TryComp<StackComponent>(item, out var stack) &&
                    !stack.Unlimited && HasComp<CashComponent>(item) && HasComp<ItemComponent>(item))
                {
                    _stacks.SetCount((item, stack), args.Amount);
                    if (stack.Count == args.Amount && !TerminatingOrDeleted(item) &&
                        !EntityManager.IsQueuedForDeletion(item))
                    {
                        _transform.SetCoordinates(item, target);
                        if (!TerminatingOrDeleted(item) && !EntityManager.IsQueuedForDeletion(item) &&
                            Transform(item).MapID == targetMap && stack.Count == args.Amount &&
                            !_containers.IsEntityInContainer(item) &&
                            Vector2.DistanceSquared(_transform.GetWorldPosition(item), targetPosition) <= 0.01f)
                        {
                            account.Balance -= args.Amount;
                            delivered = true;
                            result = SWPersonalBankResult.Withdrawn;
                        }
                    }
                }
            }
            finally
            {
                if (!delivered && !TerminatingOrDeleted(item) && !EntityManager.IsQueuedForDeletion(item))
                    Del(item);
            }
        }
        Reply(ent.Owner, args.Actor, account, result);
    }

    private bool Valid(EntityUid terminal, EntityUid actor, Guid subscription, int sequence,
        out SWPersonalBankAccountComponent account)
    {
        account = default!;
        if (subscription == Guid.Empty || sequence <= 0 ||
            !_subscriptions.TryGetValue(actor, out var active) || active.Terminal != terminal ||
            active.Id != subscription || sequence <= active.LastSequence)
            return false;

        // Consume before executing, including failed attempts, so replay can never repeat a transaction.
        active.LastSequence = sequence;
        if (!TryAccount(terminal, actor, out account))
        {
            if (_ui.IsUiOpen(terminal, SWPersonalBankUiKey.Key, actor))
                SendUnavailable(terminal, actor, subscription);
            return false;
        }
        return true;
    }

    private void SendUnavailable(EntityUid terminal, EntityUid actor, Guid subscription)
    {
        _ui.ServerSendUiMessage(terminal, SWPersonalBankUiKey.Key,
            new SWPersonalBankReply(0, SWPersonalBankResult.Unavailable, subscription), actor);
    }

    private void Reply(EntityUid terminal, EntityUid actor, SWPersonalBankAccountComponent account, SWPersonalBankResult result)
    {
        if (_subscriptions.TryGetValue(actor, out var subscription) && subscription.Terminal == terminal)
            _ui.ServerSendUiMessage(terminal, SWPersonalBankUiKey.Key,
                new SWPersonalBankReply(account.Balance, result, subscription.Id), actor);
    }
}

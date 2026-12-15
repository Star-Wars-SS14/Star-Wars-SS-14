using Content.Server.Power.EntitySystems;
using Content.Server.Stack;
using Content.Shared._SW.Economy.PersonalBank;
using Content.Shared.Cargo.Components;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Power;
using Content.Shared.Stacks;
using Robust.Server.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.Economy.PersonalBank;

public sealed class SWPersonalBankSystem : EntitySystem
{
    [Dependency] private readonly UserInterfaceSystem _ui = default!;
    [Dependency] private readonly SharedMindSystem _minds = default!;
    [Dependency] private readonly MobStateSystem _mobs = default!;
    [Dependency] private readonly SharedInteractionSystem _interaction = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedStackSystem _stacks = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly StackSystem _serverStacks = default!;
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
        SubscribeLocalEvent<SWPersonalBankSessionComponent, PlayerDetachedEvent>(OnPlayerDetached);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRestart);
    }

    private void OnRestart(RoundRestartCleanupEvent ev)
    {
        var sessions = EntityQueryEnumerator<SWPersonalBankSessionComponent>();
        while (sessions.MoveNext(out _, out var session))
            session.Terminal = null;
        var accounts = EntityQueryEnumerator<SWPersonalBankAccountComponent>();
        while (accounts.MoveNext(out _, out var account))
            account.Balance = 0;
    }

    private void OnClose(Entity<SWPersonalBankTerminalComponent> ent, ref BoundUIClosedEvent args)
    {
        if (Equals(args.UiKey, SWPersonalBankUiKey.Key) &&
            TryComp<SWPersonalBankSessionComponent>(args.Actor, out var subscription) && subscription.Terminal == ent.Owner)
            subscription.Terminal = null;
    }

    private void OnPlayerDetached(Entity<SWPersonalBankSessionComponent> ent, ref PlayerDetachedEvent args)
    {
        if (ent.Comp.Terminal is { } terminal)
            _ui.CloseUi(terminal, SWPersonalBankUiKey.Key, ent.Owner);
    }

    private bool TryAccount(EntityUid terminal, EntityUid actor, out SWPersonalBankAccountComponent account)
    {
        account = default!;
        if (!this.IsPowered(terminal, EntityManager) ||
            !_interaction.InRangeUnobstructed(actor, terminal) || HasComp<GhostComponent>(actor) ||
            !_mobs.IsAlive(actor) || !TryComp<ActorComponent>(actor, out var player) ||
            player.PlayerSession.AttachedEntity != actor ||
            !_minds.TryGetMind(player.PlayerSession, out var mind, out var mindComp) || mindComp.OwnedEntity != actor ||
            mindComp.VisitingEntity != null)
            return false;
        account = EnsureComp<SWPersonalBankAccountComponent>(mind);
        return true;
    }

    private void OnOpen(Entity<SWPersonalBankTerminalComponent> ent, ref SWPersonalBankOpen args)
    {
        if (args.Subscription == Guid.Empty || !_ui.IsUiOpen(ent.Owner, SWPersonalBankUiKey.Key, args.Actor))
            return;

        if (TryComp<SWPersonalBankSessionComponent>(args.Actor, out var active) && active.Terminal != null)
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

            if (_ui.IsUiOpen(active.Terminal.Value, SWPersonalBankUiKey.Key, args.Actor))
                _ui.CloseUi(active.Terminal.Value, SWPersonalBankUiKey.Key, args.Actor);
            active.Terminal = null;
        }
        if (!TryAccount(ent.Owner, args.Actor, out var account))
        {
            SendUnavailable(ent.Owner, args.Actor, args.Subscription);
            return;
        }
        var session = EnsureComp<SWPersonalBankSessionComponent>(args.Actor);
        session.Terminal = ent.Owner;
        session.Id = args.Subscription;
        session.LastSequence = 0;
        Reply(ent.Owner, args.Actor, account, SWPersonalBankResult.Ready);
    }

    private void OnDeposit(Entity<SWPersonalBankTerminalComponent> ent, ref SWPersonalBankDeposit args)
    {
        if (!Valid(ent.Owner, args.Actor, args.Subscription, args.Sequence, out var account))
            return;
        var result = SWPersonalBankResult.InvalidDeposit;
        var cashProto = _prototypes.Index<EntityPrototype>(_prototypes.Index(account.Currency).CashEntity);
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
        var cash = _prototypes.Index(account.Currency).CashEntity;
        if (args.Amount > 0 && args.Amount <= account.Balance && args.Amount <= _stacks.GetMaxCount(cash))
        {
            var cashProto = _prototypes.Index<EntityPrototype>(cash);
            if (cashProto.TryGetComponent<StackComponent>(out var cashStack, EntityManager.ComponentFactory) &&
                cashStack.StackTypeId is { } stackType &&
                _prototypes.Index(stackType).Spawn.Id == cash.Id &&
                Transform(ent).MapID != Robust.Shared.Map.MapId.Nullspace)
            {
                _serverStacks.SpawnAtPosition(args.Amount, stackType, Transform(ent).Coordinates);
                account.Balance -= args.Amount;
                result = SWPersonalBankResult.Withdrawn;
            }
        }
        Reply(ent.Owner, args.Actor, account, result);
    }

    private bool Valid(EntityUid terminal, EntityUid actor, Guid subscription, int sequence,
        out SWPersonalBankAccountComponent account)
    {
        account = default!;
        if (subscription == Guid.Empty || sequence <= 0 ||
            !TryComp<SWPersonalBankSessionComponent>(actor, out var active) || active.Terminal != terminal ||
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
        if (TryComp<SWPersonalBankSessionComponent>(actor, out var subscription) && subscription.Terminal == terminal)
            _ui.ServerSendUiMessage(terminal, SWPersonalBankUiKey.Key,
                new SWPersonalBankReply(account.Balance, result, subscription.Id), actor);
    }
}

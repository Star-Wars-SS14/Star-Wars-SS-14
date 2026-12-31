using System.Linq;
using Content.Server.Power.EntitySystems;
using Content.Server.Stack;
using Content.Shared._SW.Economy.PersonalBank;
using Content.Shared.Cargo.Components;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Power;
using Content.Shared.Stacks;
using Robust.Server.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.Economy.PersonalBank;

public sealed partial class SWPersonalBankSystem : EntitySystem
{
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private StackSystem _stacks = default!;

    public override void Initialize()
    {
        base.Initialize();
        Subs.BuiEvents<SWPersonalBankTerminalComponent>(SWPersonalBankUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnOpen);
            subs.Event<SWPersonalBankRequestBalance>(OnRequestBalance);
            subs.Event<SWPersonalBankDeposit>(OnDeposit);
            subs.Event<SWPersonalBankWithdraw>(OnWithdraw);
        });
        SubscribeLocalEvent<InventoryComponent, MindAddedMessage>(OnMindAdded);
        SubscribeLocalEvent<SWPersonalBankTerminalComponent, InteractUsingEvent>(OnUseCard);
        SubscribeLocalEvent<PlayerDetachedEvent>(OnPlayerDetached);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRestart);
    }

    private void OnRestart(RoundRestartCleanupEvent ev)
    {
        var accounts = EntityQueryEnumerator<SWPersonalBankAccountComponent>();
        while (accounts.MoveNext(out _, out var account))
        {
            account.Balance = 0;
            account.ReservedCapacity = 0;
            account.Version++;
        }
    }

    private void OnPlayerDetached(PlayerDetachedEvent args)
    {
        CloseBankUis(args.Entity);
    }

    private void CloseBankUis(EntityUid actor, EntityUid? except = null)
    {
        foreach (var (terminal, key) in _ui.GetActorUis(actor).ToArray())
        {
            if (key is SWPersonalBankUiKey && terminal != except)
                _ui.CloseUi(terminal, key, actor);
        }
    }

    private bool TryAccount(EntityUid terminal, EntityUid actor, out SWPersonalBankAccountComponent account, bool requestBalance = false)
    {
        account = default!;
        if (!this.IsPowered(terminal, EntityManager) ||
            !_interaction.InRangeUnobstructed(actor, terminal) || HasComp<GhostComponent>(actor) ||
            !_mobs.IsAlive(actor) || !TryComp<ActorComponent>(actor, out var player) ||
            player.PlayerSession.AttachedEntity != actor ||
            !_minds.TryGetMind(player.PlayerSession, out var mind, out var mindComp) || mindComp.OwnedEntity != actor ||
            mindComp.VisitingEntity != null)
        {
            SendUnavailable(terminal, actor, SWPersonalBankResult.Unavailable);
            return false;
        }

        if (requestBalance && HasComp<InventoryComponent>(actor))
            IssueCard(actor, mind, inHand: true);

        // EnumerateHeld starts with the active hand. Never fall back to the actor's account.
        foreach (var item in _hands.EnumerateHeld(actor))
        {
            if (!TryComp<SWPersonalBankCardComponent>(item, out var card))
                continue;

            if (!TerminatingOrDeleted(item) && !EntityManager.IsQueuedForDeletion(item) &&
                TryComp<SWPersonalBankAccountComponent>(card.Mind, out var linked) && linked.Card == item)
            {
                account = linked;
                return true;
            }

            break;
        }

        SendUnavailable(terminal, actor, SWPersonalBankResult.NoCard);
        return false;
    }

    private void OnUseCard(Entity<SWPersonalBankTerminalComponent> ent, ref InteractUsingEvent args)
    {
        if (!args.Handled && HasComp<SWPersonalBankCardComponent>(args.Used))
            args.Handled = _interaction.InteractionActivate(args.User, ent.Owner);
    }

    private void OnOpen(Entity<SWPersonalBankTerminalComponent> ent, ref BoundUIOpenedEvent args)
    {
        CloseBankUis(args.Actor, ent.Owner);
    }

    private void OnRequestBalance(Entity<SWPersonalBankTerminalComponent> ent, ref SWPersonalBankRequestBalance args)
    {
        if (TryAccount(ent.Owner, args.Actor, out var account, requestBalance: true))
            Reply(ent.Owner, args.Actor, account, SWPersonalBankResult.Ready);
    }

    private void OnDeposit(Entity<SWPersonalBankTerminalComponent> ent, ref SWPersonalBankDeposit args)
    {
        if (!Valid(ent.Owner, args.Actor, args.Card, args.Version, out var account))
            return;
        var result = SWPersonalBankResult.InvalidDeposit;
        var cashProto = _prototypes.Index<EntityPrototype>(_prototypes.Index(account.Currency).CashEntity);
        cashProto.TryComp<StackComponent>(out var cashStack, EntityManager.ComponentFactory);
        foreach (var item in _hands.EnumerateHeld(args.Actor))
        {
            if (TerminatingOrDeleted(item) || EntityManager.IsQueuedForDeletion(item) ||
                !HasComp<ItemComponent>(item) || !HasComp<CashComponent>(item) ||
                !TryComp<StackComponent>(item, out var stack) || stack.Unlimited || stack.Count <= 0 ||
                cashStack == null || stack.StackTypeId != cashStack.StackTypeId ||
                account.Balance > int.MaxValue - account.ReservedCapacity - stack.Count)
                continue;

            var amount = stack.Count;
            if (_stacks.TryUse((item, stack), amount) && stack.Count == 0)
            {
                account.Balance += amount;
                result = SWPersonalBankResult.Deposited;
            }
            break;
        }
        Reply(ent.Owner, args.Actor, account, result);
    }

    private void OnWithdraw(Entity<SWPersonalBankTerminalComponent> ent, ref SWPersonalBankWithdraw args)
    {
        if (!Valid(ent.Owner, args.Actor, args.Card, args.Version, out var account))
            return;
        var result = SWPersonalBankResult.InvalidAmount;
        var cash = _prototypes.Index(account.Currency).CashEntity;
        if (args.Amount > 0 && args.Amount <= account.Balance && args.Amount <= _stacks.GetMaxCount(cash))
        {
            var cashProto = _prototypes.Index<EntityPrototype>(cash);
            if (cashProto.TryComp<StackComponent>(out var cashStack, EntityManager.ComponentFactory) &&
                cashStack.StackTypeId is { } stackType &&
                _prototypes.Index(stackType).Spawn.Id == cash.Id &&
                Transform(ent).MapID != Robust.Shared.Map.MapId.Nullspace)
            {
                _stacks.SpawnAtPosition(args.Amount, stackType, Transform(ent).Coordinates);
                account.Balance -= args.Amount;
                result = SWPersonalBankResult.Withdrawn;
            }
        }
        Reply(ent.Owner, args.Actor, account, result);
    }

    private bool Valid(EntityUid terminal, EntityUid actor, NetEntity card, ulong version,
        out SWPersonalBankAccountComponent account)
    {
        if (!TryAccount(terminal, actor, out account))
            return false;

        // Two different accounts can have the same version. Match the displayed card as well.
        if (card != GetNetEntity(account.Card))
        {
            Reply(terminal, actor, account, SWPersonalBankResult.CardChanged);
            return false;
        }

        if (version != account.Version)
        {
            Reply(terminal, actor, account, SWPersonalBankResult.Ready);
            return false;
        }

        // Consume even failed attempts, so retries cannot execute after conditions change.
        account.Version++;
        return true;
    }

    private void SendUnavailable(EntityUid terminal, EntityUid actor, SWPersonalBankResult result)
    {
        _ui.ServerSendUiMessage(terminal, SWPersonalBankUiKey.Key,
            new SWPersonalBankReply(0, result, 0), actor);
    }

    private void Reply(EntityUid terminal, EntityUid actor, SWPersonalBankAccountComponent account, SWPersonalBankResult result)
    {
        _ui.ServerSendUiMessage(terminal, SWPersonalBankUiKey.Key,
            new SWPersonalBankReply(account.Balance, result, account.Version, GetNetEntity(account.Card), Name(account.Card)), actor);
    }
}

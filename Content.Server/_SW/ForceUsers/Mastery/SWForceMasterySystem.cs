using System.Linq;
using Content.Server.Actions;
using Content.Server.GameTicking;
using Content.Shared._SW.ForceAbilities.Mastery;
using Content.Shared.ActionBlocker;
using Content.Shared.GameTicking;
using Content.Shared.Mobs.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.ForceUsers.Mastery;

public sealed partial class SWForceMasterySystem : EntitySystem
{
    private static readonly ProtoId<SWForceMasteryCatalogPrototype> Catalog = "SWForceMastery";
    private static readonly EntProtoId MenuAction = "SWForceMasteryAction";

    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private readonly Dictionary<(NetUserId User, SWForceMasterySide Side), EntProtoId[]> _confirmed = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<SWForceSenseEvent>(OnSense);
        SubscribeLocalEvent<SWForceMasteryComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<SWForceMasteryComponent, PlayerAttachedEvent>(OnAttached);
        SubscribeLocalEvent<SWForceMasteryComponent, PlayerDetachedEvent>(OnDetached);
        SubscribeLocalEvent<SWForceMasteryComponent, BoundUIOpenedEvent>(OnUiOpened);
        Subs.BuiEvents<SWForceMasteryComponent>(SWForceMasteryUiKey.Key, subs =>
        {
            subs.Event<SWForceMasteryRequestMessage>(OnRequest);
            subs.Event<SWForceMasteryConfirmMessage>(OnConfirm);
        });
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _confirmed.Clear());
    }

    private void OnStartup(Entity<SWForceMasteryComponent> ent, ref ComponentStartup args)
    {
        // Confirmations must reach this system even if the player became unable to act after clicking.
        var data = new InterfaceData("SWForceMasteryBoundUserInterface", interactionRange: 0f, requireInputValidation: false);
        _ui.SetUi(ent.Owner, SWForceMasteryUiKey.Key, data);
        _actions.AddAction(ent.Owner, MenuAction);
        if (TryComp<ActorComponent>(ent, out var actor))
            Attach(ent, actor.PlayerSession);
    }

    private void OnAttached(Entity<SWForceMasteryComponent> ent, ref PlayerAttachedEvent args)
    {
        Attach(ent, args.Player);
    }

    private void OnDetached(Entity<SWForceMasteryComponent> ent, ref PlayerDetachedEvent args)
    {
        _ui.CloseUi(ent.Owner, SWForceMasteryUiKey.Key, ent.Owner);
    }

    private void Attach(Entity<SWForceMasteryComponent> ent, ICommonSession session)
    {
        if (ent.Comp.Ended || session.AttachedEntity != ent.Owner)
            return;

        ent.Comp.OwnerUserId ??= session.UserId;
        if (ent.Comp.OwnerUserId != session.UserId)
            return;

        if (ent.Comp.Confirmed == null && _confirmed.TryGetValue((session.UserId, ent.Comp.Side), out var choices))
        {
            var catalog = _prototypes.Index(Catalog);
            var learned = Offers(ent.Comp.Side, catalog).Where(ability => choices.Contains((EntProtoId) ability.Action));
            ApplySelection(ent, choices, learned);
            return;
        }

        if (ent.Comp.Confirmed == null && !ent.Comp.AutoOpened && _mobs.IsAlive(ent))
            ent.Comp.AutoOpened = _ui.TryOpenUi(ent.Owner, SWForceMasteryUiKey.Key, ent.Owner);
    }

    private bool HasControl(Entity<SWForceMasteryComponent> ent, EntityUid actor)
    {
        return actor == ent.Owner && !ent.Comp.Ended && ent.Comp.OwnerUserId is { } owner &&
            TryComp<ActorComponent>(actor, out var player) && player.PlayerSession.UserId == owner &&
            player.PlayerSession.AttachedEntity == actor;
    }

    private bool CanUse(Entity<SWForceMasteryComponent> ent, EntityUid actor)
    {
        return HasControl(ent, actor) && _mobs.IsAlive(actor) && _blocker.CanInteract(actor, ent.Owner);
    }

    private void OnUiOpened(Entity<SWForceMasteryComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (args.UiKey is SWForceMasteryUiKey.Key && !CanUse(ent, args.Actor))
            _ui.CloseUi(ent.Owner, SWForceMasteryUiKey.Key, args.Actor);
    }

    private void OnRequest(Entity<SWForceMasteryComponent> ent, ref SWForceMasteryRequestMessage args)
    {
        if (HasControl(ent, args.Actor))
            SendSnapshot(ent, args.Actor);
    }

    private void OnConfirm(Entity<SWForceMasteryComponent> ent, ref SWForceMasteryConfirmMessage args)
    {
        if (!HasControl(ent, args.Actor))
        {
            _ui.CloseUi(ent.Owner, SWForceMasteryUiKey.Key, args.Actor);
            return;
        }

        if (!TryConfirm(ent.Owner, args.Actor, args.Actions))
            _ui.ServerSendUiMessage(ent.Owner, SWForceMasteryUiKey.Key, new SWForceMasteryRejectedMessage(), args.Actor);
    }

    public bool TryConfirm(EntityUid body, EntityUid actor, EntProtoId[]? selection)
    {
        if (selection is not { Length: > 0 } || !TryComp<SWForceMasteryComponent>(body, out var mastery) ||
            mastery.Confirmed != null || mastery.OwnerUserId is not { } owner || !CanUse((body, mastery), actor) ||
            _ticker.RunLevel == GameRunLevel.PostRound || !_ui.IsUiOpen(body, SWForceMasteryUiKey.Key, actor))
            return false;

        var key = (owner, mastery.Side);
        if (_confirmed.ContainsKey(key))
            return false;

        var catalog = _prototypes.Index(Catalog);
        var offers = Offers(mastery.Side, catalog).ToDictionary(ability => (EntProtoId) ability.Action);
        if (selection.Length > offers.Count)
            return false;

        var remaining = catalog.Budget;
        var chosen = new HashSet<EntProtoId>();
        var abilities = new List<SWForceMasteryAbility>(selection.Length);
        foreach (var id in selection)
        {
            if (!chosen.Add(id) || !offers.TryGetValue(id, out var ability) ||
                ability.Cost <= 0 || ability.Cost > remaining || !ability.Action.TryGet(out _, _prototypes, _factory))
                return false;

            remaining -= ability.Cost;
            abilities.Add(ability);
        }

        var choices = selection.ToArray();
        _confirmed.Add(key, choices);
        ApplySelection((body, mastery), choices, abilities);
        SendSnapshot((body, mastery), actor);
        return true;
    }

    private void ApplySelection(Entity<SWForceMasteryComponent> ent, EntProtoId[] choices, IEnumerable<SWForceMasteryAbility> abilities)
    {
        ent.Comp.Confirmed = choices;
        foreach (var ability in abilities)
        {
            EntityManager.AddComponents(ent, ability.Components, removeExisting: false);

            // The older components grant their actions during initialization.
            if (!_actions.GetActions(ent).Any(action => MetaData(action).EntityPrototype?.ID == ability.Action.Id))
                _actions.AddAction(ent, ability.Action.Id);
        }
    }

    private void SendSnapshot(Entity<SWForceMasteryComponent> ent, EntityUid actor)
    {
        var catalog = _prototypes.Index(Catalog);
        var offers = new List<SWForceMasteryOffer>();
        foreach (var ability in Offers(ent.Comp.Side, catalog).OrderBy(ability => ability.Cost))
        {
            if (ability.Action.TryGet(out var action, _prototypes, _factory))
                offers.Add(new SWForceMasteryOffer(ability.Action, ability.Cost, ability.Description, action.UseDelay, ability.Side == null));
        }

        // BUI component states replicate to nearby players. Send the selection only to its owner.
        var snapshot = new SWForceMasteryState(ent.Comp.Side, catalog.Budget, offers.ToArray(), ent.Comp.Confirmed);
        _ui.ServerSendUiMessage(ent.Owner, SWForceMasteryUiKey.Key, snapshot, actor);
    }

    private static IEnumerable<SWForceMasteryAbility> Offers(SWForceMasterySide side, SWForceMasteryCatalogPrototype catalog)
    {
        return catalog.Abilities.Where(ability => ability.Side == null || ability.Side == side);
    }

    /// <summary>Retires the selector and its actions on the body replaced by a Global War return.</summary>
    public void EndLife(EntityUid body)
    {
        if (!TryComp<SWForceMasteryComponent>(body, out var mastery))
            return;

        mastery.Ended = true;
        _ui.CloseUi(body, SWForceMasteryUiKey.Key, body);
        var ids = mastery.Confirmed?.ToHashSet() ?? new HashSet<EntProtoId>();
        ids.Add(MenuAction);
        foreach (var action in _actions.GetActions(body).ToArray())
        {
            if (MetaData(action).EntityPrototype is { } prototype && ids.Contains(prototype))
                _actions.RemoveAction(action.AsNullable());
        }
    }
}

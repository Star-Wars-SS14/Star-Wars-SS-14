using Content.Shared._SW.Items;
using Content.Shared.ActionBlocker;
using Content.Shared.CombatMode;
using Content.Shared.Gibbing;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Tools.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;

namespace Content.Server._SW.Items;

public sealed partial class SWExchangeRigSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private GibbingSystem _gib = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWExchangeRigKitComponent, UseInHandEvent>(OnOpen);
        SubscribeLocalEvent<SWExchangeRigDetonatorComponent, UseInHandEvent>(OnDetonate);
        SubscribeLocalEvent<InventoryComponent, InteractUsingEvent>(OnCut);
    }

    private void OnOpen(Entity<SWExchangeRigKitComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || _hands.GetActiveItem(args.User) != ent.Owner)
            return;

        args.Handled = true;
        var rig = SpawnNextToOrDrop("SWExchangeRig", args.User);
        var detonator = SpawnNextToOrDrop("SWExchangeRigDetonator", args.User);
        Comp<SWExchangeRigDetonatorComponent>(detonator).Rig = rig;
        _transform.DetachEntity(ent.Owner, Transform(ent));
        QueueDel(ent);
        _hands.TryPickupAnyHand(args.User, detonator);
    }

    private void OnCut(Entity<InventoryComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || args.User == ent.Owner || _combat.IsInCombatMode(args.User) ||
            _hands.GetActiveItem(args.User) != args.Used || !_tool.HasQuality(args.Used, SharedToolSystem.CutQuality) ||
            !_inventory.TryGetSlotEntity(ent.Owner, "belt", out var rig) ||
            !TryComp<SWExchangeRigComponent>(rig, out var component) ||
            !_blocker.CanInteract(args.User, ent.Owner) || !_interaction.InRangeUnobstructed(args.User, ent.Owner))
            return;

        args.Handled = true;
        component.Cutting = true;
        try
        {
            _inventory.TryUnequip(args.User, ent.Owner, "belt");
        }
        finally
        {
            component.Cutting = false;
        }
    }

    private void OnDetonate(Entity<SWExchangeRigDetonatorComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || _hands.GetActiveItem(args.User) != ent.Owner)
            return;

        args.Handled = true;
        if (ent.Comp.Rig is not { } rig || TerminatingOrDeleted(rig) || !HasComp<SWExchangeRigComponent>(rig))
        {
            _popup.PopupEntity(Loc.GetString("sw-exchange-rig-no-target"), args.User, args.User);
            return;
        }

        var wearer = Transform(rig).ParentUid;
        if (!_inventory.TryGetSlotEntity(wearer, "belt", out var equipped) || equipped != rig)
        {
            _popup.PopupEntity(Loc.GetString("sw-exchange-rig-no-target"), args.User, args.User);
            return;
        }

        if (TerminatingOrDeleted(wearer) || EntityManager.IsQueuedForDeletion(wearer))
            return;

        var coords = Transform(wearer).Coordinates;
        var giblets = _gib.Gib(wearer, dropGiblets: false, user: args.User);
        if (!EntityManager.IsQueuedForDeletion(wearer))
        {
            _popup.PopupEntity(Loc.GetString("sw-exchange-rig-no-target"), args.User, args.User);
            return;
        }

        foreach (var giblet in giblets)
        {
            if (giblet != rig)
                _transform.DropNextTo(giblet, wearer);
        }

        QueueDel(rig);
        ent.Comp.Rig = null;
        Spawn("EffectSparks", coords);
        _audio.PlayPvs(new SoundCollectionSpecifier("ExplosionSmall"), coords);
        QueueDel(ent);
    }
}

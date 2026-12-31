using Content.Shared._SW.GunPreparation;
using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Server._SW.GunPreparation;

public sealed partial class SWGunWieldPreparationSystem : EntitySystem
{
    [Dependency] private SharedDoAfterSystem _doAfterSystem = default!;
    [Dependency] private SharedPopupSystem _popupSystem = default!;
    [Dependency] private SharedWieldableSystem _wieldableSystem = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private ISharedPlayerManager _player = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWGunWieldPreparationComponent, HandSelectedEvent>(OnSelect);
        SubscribeLocalEvent<SWGunWieldPreparationComponent, HandDeselectedEvent>(OnDeselect);
        SubscribeLocalEvent<SWGunWieldPreparationComponent, EntGotInsertedIntoContainerMessage>(OnInsert);
        SubscribeLocalEvent<SWGunWieldPreparationComponent, SWPreparationFinishedDoAfterEvent>(OnFinish);
        SubscribeLocalEvent<SWGunWieldPreparationComponent, ItemUnwieldedEvent>(OnUnwielded);
        SubscribeLocalEvent<SWPreparationWieldGunUserComponent, WieldAttemptEvent>(OnAttemptWield);
        SubscribeLocalEvent<SWPreparationWieldGunUserComponent, MoveEvent>(OnMove);
    }

    private void OnSelect(Entity<SWGunWieldPreparationComponent> ent, ref HandSelectedEvent args)
    {
        var comp = EnsureComp<SWPreparationWieldGunUserComponent>(args.User);
        comp.Gun = ent;
        ent.Comp.CurrentUser = args.User;
    }

    private void OnDeselect(Entity<SWGunWieldPreparationComponent> ent, ref HandDeselectedEvent args)
    {
        CancelPreparation(ent);
        if (_net.IsServer)
        {
            if (_hands.GetHandCount(args.User) > 2 &&
                TryComp<WieldableComponent>(ent, out var wieldable) && wieldable.Wielded)
                _wieldableSystem.TryUnwield((ent.Owner, wieldable), args.User);
            SetPrepared(ent, false);
        }
        DisablePreparation(ent);
    }

    private void OnInsert(Entity<SWGunWieldPreparationComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        CancelPreparation(ent);
        if (_net.IsServer)
            SetPrepared(ent, false);
        DisablePreparation(ent);
    }

    private void CancelPreparation(Entity<SWGunWieldPreparationComponent> ent)
    {
        var id = ent.Comp.PreparationDoAfter;
        ent.Comp.PreparationDoAfter = null;
        if (_doAfterSystem.IsRunning(id))
            _doAfterSystem.Cancel(id);
    }
    private void OnUnwielded(Entity<SWGunWieldPreparationComponent> ent, ref ItemUnwieldedEvent args)
    {
        if (_net.IsServer)
            SetPrepared(ent, false);
    }

    private void OnFinish(Entity<SWGunWieldPreparationComponent> ent, ref SWPreparationFinishedDoAfterEvent args)
    {
        if (ent.Comp.PreparationDoAfter == args.DoAfter.Id)
            ent.Comp.PreparationDoAfter = null;

        if (!_net.IsServer || args.Cancelled || ent.Comp.CurrentUser != args.User ||
            !TryComp<SWPreparationWieldGunUserComponent>(args.User, out var user) || user.Gun?.Owner != ent.Owner ||
            !_hands.TryGetActiveItem(args.User, out var active) || active != ent.Owner ||
            !TryComp<WieldableComponent>(ent, out var wieldable))
            return;

        // The attempt event needs this value while TryWield runs; replicate only the final result.
        ent.Comp.Prepared = true;
        var success = _wieldableSystem.TryWield((ent.Owner, wieldable), args.User);
        ent.Comp.Prepared = success;
        Dirty(ent);
        if (success && wieldable.WieldSound != null)
            _audio.PlayEntity(wieldable.WieldSound, Filter.Entities(args.User), ent.Owner, false);
    }

    private void SetPrepared(Entity<SWGunWieldPreparationComponent> ent, bool value)
    {
        if (ent.Comp.Prepared == value)
            return;
        ent.Comp.Prepared = value;
        Dirty(ent);
    }

    private void DisablePreparation(Entity<SWGunWieldPreparationComponent> ent)
    {
        var user = ent.Comp.CurrentUser;
        if (user != null && TryComp<SWPreparationWieldGunUserComponent>(user, out var comp) && comp.Gun?.Owner == ent.Owner)
            RemComp<SWPreparationWieldGunUserComponent>(user.Value);
        ent.Comp.CurrentUser = null;
    }

    private void OnAttemptWield(Entity<SWPreparationWieldGunUserComponent> ent, ref WieldAttemptEvent args)
    {
        if (!TryComp<SWGunWieldPreparationComponent>(args.Wielded, out var preparation))
            return;

        if (!_hands.TryGetActiveItem(ent.Owner, out var active) || active != args.Wielded)
        {
            args.Cancel();
            return;
        }

        if (preparation.Prepared)
            return;

        args.Cancel();
        if (ent.Comp.Gun == null || ent.Comp.Gun.Value.Owner != args.Wielded)
            return;
        var gun = ent.Comp.Gun.Value;
        var doafterArgs = new DoAfterArgs(EntityManager, ent.Owner, gun.Comp.PreparationTime,
            new SWPreparationFinishedDoAfterEvent(), gun)
        {
            NeedHand = true,
            BreakOnDamage = true,
            BreakOnDropItem = true,
            BreakOnHandChange = true,
            BreakOnMove = true,
            Hidden = true,
            CancelDuplicate = false
        };
        if (_doAfterSystem.TryStartDoAfter(doafterArgs, out var id) && _doAfterSystem.IsRunning(id))
            gun.Comp.PreparationDoAfter = id;
    }

    private void OnMove(Entity<SWPreparationWieldGunUserComponent> ent, ref MoveEvent args)
    {
        if (args.NewPosition == args.OldPosition)
            return;

        if (_net.IsServer)
        {
            if (ent.Comp.Gun == null || !ent.Comp.Gun.Value.Comp.Prepared)
                return;
            var gun = ent.Comp.Gun.Value;
            SetPrepared(gun, false);
            _wieldableSystem.TryUnwield((gun.Owner, Comp<WieldableComponent>(gun)), ent.Owner);
            _popupSystem.PopupEntity(Loc.GetString("sw-preparation-break"), gun.Owner, gun.Owner);
            return;
        }

        // The local component can arrive through replication without a hand-selection event.
        if (_player.LocalEntity != ent.Owner || !_hands.TryGetActiveItem(ent.Owner, out var item) ||
            !TryComp<SWGunWieldPreparationComponent>(item, out var preparation) || !preparation.Prepared ||
            !TryComp<WieldableComponent>(item, out var wieldable) || !wieldable.Wielded)
            return;
        SetPrepared((item.Value, preparation), false);
        _wieldableSystem.TryUnwield((item.Value, wieldable), ent.Owner);
    }
}

public sealed partial class SWRequestPreparationEvent : InstantActionEvent;

[Serializable, NetSerializable]
public sealed partial class SWPreparationFinishedDoAfterEvent : SimpleDoAfterEvent;

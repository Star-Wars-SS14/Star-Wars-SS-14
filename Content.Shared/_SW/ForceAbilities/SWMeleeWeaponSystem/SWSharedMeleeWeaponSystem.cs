using System;
using System.Numerics;
using Content.Shared.CombatMode;
using Robust.Shared.Player;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Reflect;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Timing;

namespace Content.Shared._SW.ForceAbilities.SWMeleeWeaponSystem;

public abstract partial class SWSharedMeleeWeaponSystem : EntitySystem
{
    private const string HitBlockedPopup = "sw-weapon-block-hit-blocked";
    private const string LowerBlockPopup = "sw-weapon-block-lower";
    private const string AlreadyBlockingPopup = "sw-weapon-block-already-blocking";
    private const string BlockCooldownPopup = "sw-weapon-block-cooldown";
    private const string RaiseBlockPopup = "sw-weapon-block-raise";
    private static readonly ProtoId<TagPrototype> LightsaberTag = "SWEnergySwordTag";

    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private IGameTiming _gameTiming = default!;
    [Dependency] protected SharedPopupSystem PopupSystem = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeAllEvent<SWTryReflectEvent>(OnTryBlock);
        SubscribeAllEvent<SWUpdateReflectAimEvent>(OnUpdateAim);
        SubscribeLocalEvent<SWWeaponBlockComponent, SWGetReflectAimEvent>(OnGetReflectAim);
        SubscribeLocalEvent<SWWeaponBlockComponent, HandSelectedEvent>(OnSelectInHand);
        SubscribeLocalEvent<SWWeaponBlockComponent, HandDeselectedEvent>(OnDeselectInHand);
        SubscribeLocalEvent<SWWeaponBlockComponent, GotUnequippedHandEvent>(OnUnequippedHand);
        SubscribeLocalEvent<SWWeaponBlockComponent, ItemToggledEvent>(OnWeaponToggled);
        SubscribeLocalEvent<MeleeWeaponComponent, MeleeHitEvent>(OnMeleeHit);
        SubscribeLocalEvent<SWWeaponBlockComponent, AttemptMeleeEvent>(OnAttemptMelee);
        SubscribeLocalEvent<SWForceUserBlockComponent, HitByLightningEvent>(OnLightningHit);
    }

    private void OnMeleeHit(Entity<MeleeWeaponComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit)
            return;

        foreach (var entity in args.HitEntities)
        {
            if (!TryGetCurrentBlockWeapon(entity, out var blockWeapon) ||
                !blockWeapon.Comp.IsBlocking ||
                !blockWeapon.Comp.BlocksMelee)
            {
                continue;
            }

            OnSuccessfulMeleeBlock(blockWeapon.Owner, entity, ent.Owner, args.User);
            args.Handled = true;
            PopupSystem.PopupPredicted(Loc.GetString(HitBlockedPopup), ent.Owner, null, PopupType.Medium);
            DisableBlock(blockWeapon);
            break;
        }
    }

    protected virtual void OnSuccessfulMeleeBlock(EntityUid weapon, EntityUid defender, EntityUid attackingWeapon, EntityUid attacker) { }

    private void OnDeselectInHand(Entity<SWWeaponBlockComponent> ent, ref HandDeselectedEvent args)
    {
        ClearBlockUser(ent, args.User);
    }

    private void OnUnequippedHand(Entity<SWWeaponBlockComponent> ent, ref GotUnequippedHandEvent args)
    {
        ClearBlockUser(ent, args.User);
    }

    private void OnWeaponToggled(Entity<SWWeaponBlockComponent> ent, ref ItemToggledEvent args)
    {
        if (!args.Activated)
            DisableBlock(ent);
    }

    private void ClearBlockUser(Entity<SWWeaponBlockComponent> ent, EntityUid user)
    {
        if (ent.Comp.CurrentUser != user)
            return;

        DisableBlock(ent);

        ent.Comp.CurrentUser = null;
    }

    private void OnSelectInHand(Entity<SWWeaponBlockComponent> ent, ref HandSelectedEvent args)
    {
        if (!CanUseBlockWeapon(args.User, ent.Comp))
            return;

        ent.Comp.CurrentUser = args.User;

    }

    private void OnAttemptMelee(Entity<SWWeaponBlockComponent> ent, ref AttemptMeleeEvent args)
    {
        if (ent.Comp.IsBlocking)
            DisableBlock(ent);
    }

    private void DisableBlock(Entity<SWWeaponBlockComponent> ent)
    {
        if (!ent.Comp.IsBlocking)
            return;

        PopupSystem.PopupPredicted(Loc.GetString(LowerBlockPopup), ent.Comp.CurrentUser ?? ent.Owner, null, PopupType.Medium);
        RestoreProjectileReflection(ent);
        ent.Comp.NextReflectionAvailable = _gameTiming.CurTime + TimeSpan.FromSeconds(ent.Comp.DelayBetweenBlocks);
        ent.Comp.IsBlocking = false;
        ent.Comp.ReflectAim = null;
        if (ent.Comp.BlockInhand != null)
            _appearance.SetData(ent.Owner, SWWeaponBlockVisuals.Blocking, false);
    }

    private void OnTryBlock(SWTryReflectEvent ev, EntitySessionEventArgs args)
    {
        var weapon = GetEntity(ev.Weapon);
        if (!TryComp<SWWeaponBlockComponent>(weapon, out var comp))
            return;

        if (args.SenderSession.AttachedEntity is not { } user || comp.CurrentUser != user ||
            !_hands.TryGetActiveItem(user, out var active) || active != weapon ||
            !_combat.IsInCombatMode(user) || !CanUseBlockWeapon(user, comp))
            return;

        if (!_toggle.IsActivated(weapon))
            return;

        var ent = (weapon, comp);
        if (CanBlock(ent))
        {
            EnableBlock(ent);
            SetReflectAim(ent, ev.Direction);
        }
        else if (comp.IsBlocking)
        {
            PopupSystem.PopupPredicted(Loc.GetString(AlreadyBlockingPopup), weapon, null, PopupType.Medium);
        }
        else if (_gameTiming.CurTime < comp.NextReflectionAvailable)
        {
            PopupSystem.PopupPredicted(Loc.GetString(BlockCooldownPopup), weapon, null, PopupType.Medium);
        }
    }

    private void OnUpdateAim(SWUpdateReflectAimEvent ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } user)
            return;

        var weapon = GetEntity(ev.Weapon);
        if (!TryComp<SWWeaponBlockComponent>(weapon, out var comp) ||
            !CanAimReflection((weapon, comp), out var owner) || owner != user)
            return;

        SetReflectAim((weapon, comp), ev.Direction);
    }

    private void SetReflectAim(Entity<SWWeaponBlockComponent> weapon, Vector2 direction)
    {
        if (!_tag.HasTag(weapon.Owner, LightsaberTag) ||
            !float.IsFinite(direction.X) || !float.IsFinite(direction.Y) ||
            direction.LengthSquared() < 0.0001f || !float.IsFinite(direction.LengthSquared()))
        {
            weapon.Comp.ReflectAim = null;
            return;
        }

        weapon.Comp.ReflectAim = Vector2.Normalize(direction);
        weapon.Comp.ReflectAimTime = _gameTiming.CurTime;
    }

    private void OnGetReflectAim(Entity<SWWeaponBlockComponent> ent, ref SWGetReflectAimEvent args)
    {
        if (!TryGetReflectAim(ent.Owner, out _, out var direction, out var spread))
            return;

        args.Valid = true;
        args.Direction = direction;
        args.Spread = spread;
    }

    private bool CanAimReflection(Entity<SWWeaponBlockComponent> weapon, out EntityUid user)
    {
        user = default;
        var comp = weapon.Comp;
        if (comp.CurrentUser is not { } currentUser || comp.DirectedReflectSpread == null ||
            !comp.IsBlocking || !comp.BlocksProjectiles || comp.BlockEndTime <= _gameTiming.CurTime ||
            !_tag.HasTag(weapon.Owner, LightsaberTag) || !_toggle.IsActivated(weapon.Owner) ||
            !_combat.IsInCombatMode(currentUser) || !CanUseBlockWeapon(currentUser, comp) ||
            !_hands.TryGetActiveItem(currentUser, out var active) || active != weapon.Owner)
            return false;

        user = currentUser;
        return true;
    }

    public bool TryGetReflectAim(EntityUid weapon, out EntityUid user, out Vector2 direction, out Angle spread)
    {
        user = default;
        direction = default;
        spread = default;
        if (!TryComp<SWWeaponBlockComponent>(weapon, out var comp) ||
            !CanAimReflection((weapon, comp), out user) ||
            _gameTiming.CurTime - comp.ReflectAimTime > TimeSpan.FromSeconds(1) ||
            comp.ReflectAim is not { } aim || comp.DirectedReflectSpread is not { } configuredSpread)
            return false;

        spread = configuredSpread;
        direction = aim;
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<SWWeaponBlockComponent>();
        while (query.MoveNext(out var ent, out var comp))
        {
            if (comp.BlockEndTime <= _gameTiming.CurTime && comp.IsBlocking)
                DisableBlock((ent, comp));
        }
    }

    private void EnableBlock(Entity<SWWeaponBlockComponent> weapon)
    {
        PopupSystem.PopupPredicted(Loc.GetString(RaiseBlockPopup), weapon.Comp.CurrentUser ?? weapon.Owner, null, PopupType.Medium);
        EnableProjectileReflection(weapon);
        weapon.Comp.IsBlocking = true;
        if (weapon.Comp.BlockInhand != null)
            _appearance.SetData(weapon.Owner, SWWeaponBlockVisuals.Blocking, true);
        weapon.Comp.BlockEndTime = _gameTiming.CurTime + TimeSpan.FromSeconds(weapon.Comp.BlockDuration);
    }

    private void OnLightningHit(Entity<SWForceUserBlockComponent> ent, ref HitByLightningEvent args)
    {
        if (args.Cancelled)
            return;

        foreach (var held in _hands.EnumerateHeld(ent.Owner))
        {
            if (!_tag.HasTag(held, LightsaberTag) || !_toggle.IsActivated(held))
                continue;

            args.Cancel();
            PopupSystem.PopupPredicted(Loc.GetString(HitBlockedPopup), ent.Owner, null, PopupType.Medium);
            return;
        }
    }

    public bool BlockAvailable(Entity<SWWeaponBlockComponent> weapon)
    {
        if (weapon.Comp.CurrentUser == null || !CanUseBlockWeapon(weapon.Comp.CurrentUser.Value, weapon.Comp))
            return false;

        if (!_hands.TryGetActiveItem(weapon.Comp.CurrentUser.Value, out var activeItem) || activeItem != weapon.Owner)
            return false;

        if (!weapon.Comp.BlocksMelee && !weapon.Comp.BlocksProjectiles)
            return false;

        if (TryComp<ItemToggleComponent>(weapon.Owner, out var toggleComp) && !toggleComp.Activated)
            return false;

        return true;
    }

    public bool CanBlock(Entity<SWWeaponBlockComponent> weapon)
    {
        if (!BlockAvailable(weapon))
            return false;

        return _gameTiming.CurTime >= weapon.Comp.NextReflectionAvailable && !weapon.Comp.IsBlocking;
    }

    private bool CanUseBlockWeapon(EntityUid user, SWWeaponBlockComponent comp)
    {
        return !comp.RequiresForceUser || HasComp<SWForceUserBlockComponent>(user);
    }

    private void EnableProjectileReflection(Entity<SWWeaponBlockComponent> weapon)
    {
        if (!weapon.Comp.BlocksProjectiles || !TryComp<ReflectComponent>(weapon.Owner, out var reflect))
            return;

        weapon.Comp.StoredReflectProb ??= reflect.ReflectProb;
        reflect.ReflectProb = weapon.Comp.ProjectileReflectProb;
        Dirty(weapon.Owner, reflect);
    }

    private void RestoreProjectileReflection(Entity<SWWeaponBlockComponent> weapon)
    {
        if (weapon.Comp.StoredReflectProb == null || !TryComp<ReflectComponent>(weapon.Owner, out var reflect))
            return;

        reflect.ReflectProb = weapon.Comp.StoredReflectProb.Value;
        weapon.Comp.StoredReflectProb = null;
        Dirty(weapon.Owner, reflect);
    }

    private bool TryGetCurrentBlockWeapon(EntityUid user, out Entity<SWWeaponBlockComponent> weapon)
    {
        if (_hands.TryGetActiveItem(user, out var activeItem) &&
            TryComp<SWWeaponBlockComponent>(activeItem.Value, out var comp) &&
            comp.CurrentUser == user)
        {
            weapon = (activeItem.Value, comp);
            return true;
        }

        weapon = default;
        return false;
    }
}

[Serializable, NetSerializable]
public sealed class SWTryReflectEvent : EntityEventArgs
{
    public readonly NetEntity Weapon;
    public readonly Vector2 Direction;

    public SWTryReflectEvent(NetEntity weapon, Vector2 direction)
    {
        Weapon = weapon;
        Direction = direction;
    }
}

[Serializable, NetSerializable]
public sealed class SWUpdateReflectAimEvent(NetEntity weapon, Vector2 direction) : EntityEventArgs
{
    public readonly NetEntity Weapon = weapon;
    public readonly Vector2 Direction = direction;
}

[ByRefEvent]
public struct SWGetReflectAimEvent
{
    public bool Valid;
    public Vector2 Direction;
    public Angle Spread;
}

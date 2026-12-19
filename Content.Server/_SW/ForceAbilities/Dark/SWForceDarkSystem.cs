using System.Numerics;
using Content.Server.Beam;
using Content.Shared._SW;
using Content.Shared._SW.Droids;
using Content.Shared._SW.ForceAbilities;
using Content.Shared._SW.ForceAbilities.SWStrangulateAbility;
using Content.Shared._SW.ForceAbilities.SWStrangulatуAbility;
using Content.Shared._SW.TaskSystem;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Body.Systems;
using Content.Shared.Corvax.Ipc;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Radio.Components;
using Content.Shared.Tag;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._SW.ForceAbilities;

public sealed partial class SWForceDarkSystem : EntitySystem
{
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";
    private static readonly ProtoId<DamageTypePrototype> Heat = "Heat";
    private static readonly ProtoId<DamageTypePrototype> Cellular = "Cellular";
    private static readonly ProtoId<TagPrototype> ForceUser = "ForceUser";
    private static readonly EntProtoId ScreamSlowdown = "SWForceScreamSlowdown";
    private static readonly int[] LightningDamage = [30, 22, 15, 10];
    private static readonly SoundPathSpecifier WoundSound = new("/Audio/Weapons/punch2.ogg");
    private static readonly SoundPathSpecifier ChargeSound = new("/Audio/Misc/woosh.ogg");
    private static readonly SoundPathSpecifier ScreamSound = new("/Audio/Voice/Human/malescream_guardian.ogg");
    private static readonly SoundPathSpecifier DrainSound = new("/Audio/Magic/forcewall.ogg");
    private static readonly SoundPathSpecifier LightningPreparationSound = new("/Audio/Effects/Lightning/strobe.ogg");

    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly SharedContainerSystem _containers = default!;
    [Dependency] private readonly ActionBlockerSystem _blocker = default!;
    [Dependency] private readonly BeamSystem _beam = default!;
    [Dependency] private readonly BloodstreamSystem _blood = default!;
    [Dependency] private readonly DamageableSystem _damage = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly MobStateSystem _mobs = default!;
    [Dependency] private readonly MovementModStatusSystem _movement = default!;
    [Dependency] private readonly SharedDoAfterSystem _doAfter = default!;
    [Dependency] private readonly SharedInteractionSystem _interaction = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;
    [Dependency] private readonly SharedStaminaSystem _stamina = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SWForceEffectsSystem _fx = default!;
    [Dependency] private readonly SWForceLightSystem _light = default!;
    [Dependency] private readonly TagSystem _tags = default!;
    [Dependency] private readonly ThrowingSystem _throwing = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<SWForceWoundEvent>(OnWound);
        SubscribeLocalEvent<SWForceFearEvent>(OnFear);
        SubscribeLocalEvent<SWForceChargeEvent>(OnCharge);
        SubscribeLocalEvent<SWForceScreamEvent>(OnScream);
        SubscribeLocalEvent<SWForceDrainEvent>(OnDrain);
        SubscribeLocalEvent<SWForceChainLightningEvent>(OnChainLightning);
        SubscribeLocalEvent<SWForceLightningPreparedEvent>(OnLightningPrepared);
        SubscribeLocalEvent<SWForceChargingComponent, LandEvent>(OnChargeLand);
        SubscribeLocalEvent<SWForceChargingComponent, StopThrowEvent>(OnChargeStop);
    }

    private bool IsDroid(EntityUid target)
    {
        return HasComp<SWDroidRepairableComponent>(target) || HasComp<SWDroidCommandableComponent>(target) ||
            HasComp<BorgChassisComponent>(target) ||
            HasComp<IpcComponent>(target);
    }

    private bool CanReachMob(EntityUid user, EntityUid target, float range)
    {
        if (user == target || TerminatingOrDeleted(user) || TerminatingOrDeleted(target) ||
            !HasComp<MobStateComponent>(target) || _mobs.IsDead(target) || _containers.IsEntityInContainer(target))
            return false;

        return _interaction.InRangeUnobstructed(_transform.GetMapCoordinates(user), _transform.GetMapCoordinates(target),
            range, predicate: obstacle => obstacle == user || obstacle == target);
    }

    private bool CanTarget(EntityTargetActionEvent args, float range)
    {
        return !args.Handled && CanCast(args.Performer) && CanReachMob(args.Performer, args.Target, range) &&
            _blocker.CanAttack(args.Performer, args.Target);
    }

    private bool CanCast(EntityUid user)
    {
        return !TerminatingOrDeleted(user) && _mobs.IsAlive(user) && !_containers.IsEntityInContainer(user) &&
            _blocker.CanInteract(user, null);
    }

    private void DealDamage(EntityUid user, EntityUid target, ProtoId<DamageTypePrototype> type, int amount)
    {
        _damage.TryChangeDamage(target, new DamageSpecifier { DamageDict = { [type] = amount } }, origin: user);
    }

    private void OnWound(SWForceWoundEvent args)
    {
        if (!CanTarget(args, 5f) || IsDroid(args.Target) || !HasComp<DamageableComponent>(args.Target))
            return;

        DealDamage(args.Performer, args.Target, Blunt, 10);
        _blood.TryModifyBleedAmount(args.Target, 0.4f);
        _audio.PlayPvs(WoundSound, args.Target);
        _fx.Play(SWForceEffect.Wound, args.Performer, args.Target);
        args.Handled = true;
    }

    private void OnFear(SWForceFearEvent args)
    {
        if (!CanTarget(args, 6f) || IsDroid(args.Target) ||
            _tags.HasTag(args.Target, ForceUser) || HasComp<SWForceUserBlockComponent>(args.Target) ||
            (TryComp<SWForceInspiredComponent>(args.Target, out var inspired) && _light.HasInspiration((args.Target, inspired))))
            return;

        EnsureComp<SWForceFearedComponent>(args.Target).ExpiresAt = _timing.CurTime + TimeSpan.FromSeconds(4);
        _fx.Play(SWForceEffect.Fear, args.Performer, args.Target, 4f);
        args.Handled = true;
    }

    private void OnCharge(SWForceChargeEvent args)
    {
        const float speed = 16f;
        var user = args.Performer;
        if (!CanTarget(args, 7f) || !_blocker.CanMove(user) || SameFaction(user, args.Target) ||
            HasComp<SWForceChargingComponent>(user) || HasComp<ThrownItemComponent>(user))
            return;

        var origin = _transform.GetMapCoordinates(user);
        var delta = _transform.GetMapCoordinates(args.Target).Position - origin.Position;
        var distance = delta.Length();
        if (distance < 3f)
            return;

        var travel = delta * ((distance - 0.7f) / distance);
        if (!_throwing.TryThrow(user, travel, speed, recoil: false, animated: false, playSound: false, doSpin: false))
            return;

        var charge = EnsureComp<SWForceChargingComponent>(user);
        charge.Target = args.Target;
        charge.Deadline = _timing.CurTime + TimeSpan.FromSeconds(travel.Length() / speed + 0.1);
        _audio.PlayPvs(ChargeSound, user);
        _fx.Play(SWForceEffect.Charge, user, user, travel.Length() / speed);
        args.Handled = true;
    }

    private bool SameFaction(EntityUid user, EntityUid target)
    {
        return TryComp<SWFactionMemberComponent>(user, out var faction) && !string.IsNullOrEmpty(faction.Faction) &&
            TryComp<SWFactionMemberComponent>(target, out var other) && faction.Faction == other.Faction;
    }

    private void OnChargeLand(Entity<SWForceChargingComponent> ent, ref LandEvent args)
    {
        FinishCharge(ent);
    }

    private void OnChargeStop(Entity<SWForceChargingComponent> ent, ref StopThrowEvent args)
    {
        FinishCharge(ent);
    }

    private void FinishCharge(Entity<SWForceChargingComponent> ent)
    {
        var target = ent.Comp.Target;
        _physics.SetLinearVelocity(ent, Vector2.Zero);
        RemComp(ent, ent.Comp);
        if (!CanReachMob(ent, target, 1.35f) || !_blocker.CanAttack(ent, target))
            return;

        DealDamage(ent, target, Blunt, 15);
        _audio.PlayPvs(WoundSound, target);
        _fx.Play(SWForceEffect.Impact, ent, target);
    }

    private void OnScream(SWForceScreamEvent args)
    {
        const float range = 5f;
        const float halfConeCosine = 0.707107f;
        var user = args.Performer;
        if (args.Handled || !CanCast(user) || !_blocker.CanAttack(user))
            return;

        var origin = _transform.GetMapCoordinates(user);
        var aim = _transform.ToMapCoordinates(args.Target);
        var direction = aim.Position - origin.Position;
        if (aim.MapId != origin.MapId || direction.LengthSquared() < 0.0001f)
            return;

        direction = Vector2.Normalize(direction);
        foreach (var (target, _) in _lookup.GetEntitiesInRange<MobStateComponent>(origin, range, LookupFlags.Uncontained))
        {
            if (!CanReachMob(user, target, range) || !_blocker.CanAttack(user, target))
                continue;

            var delta = _transform.GetMapCoordinates(target).Position - origin.Position;
            if (Vector2.Dot(delta, direction) < delta.Length() * halfConeCosine)
                continue;

            _stamina.TakeStaminaDamage(target, 30f, source: user);
            _movement.TryUpdateMovementSpeedModDuration(target, ScreamSlowdown, TimeSpan.FromSeconds(3), 0.75f);

            if (!_inventory.TryGetSlotEntity(target, "ears", out var ears) || !HasComp<HeadsetComponent>(ears))
                EnsureComp<SWForceMuffledComponent>(target).ExpiresAt = _timing.CurTime + TimeSpan.FromSeconds(4);
        }

        _audio.PlayPvs(ScreamSound, user);
        _fx.Scream(user, direction);
        args.Handled = true;
    }

    private void OnChainLightning(SWForceChainLightningEvent args)
    {
        if (!CanTarget(args, 7f) || !HasComp<DamageableComponent>(args.Target) || IsStrangling(args.Performer))
            return;

        var user = args.Performer;
        var cast = new DoAfterArgs(EntityManager, user, 1.2f, new SWForceLightningPreparedEvent(), user, target: args.Target)
        {
            BreakOnDamage = true,
            DamageThreshold = FixedPoint2.Epsilon,
            Broadcast = true,
            DistanceThreshold = null,
            RequireCanInteract = false,
        };
        if (!_doAfter.TryStartDoAfter(cast))
            return;

        EnsureComp<SWForceChannelingComponent>(user);
        _audio.PlayPvs(LightningPreparationSound, user);
        _fx.Play(SWForceEffect.Lightning, user, user, 1.2f);
        args.Handled = true;
    }

    private void OnLightningPrepared(SWForceLightningPreparedEvent args)
    {
        var user = args.User;
        if (TerminatingOrDeleted(user))
            return;

        RemComp<SWForceChannelingComponent>(user);
        if (args.Cancelled || args.Target is not { } target ||
            !CanCast(user) || !CanReachMob(user, target, 7f) || !_blocker.CanAttack(user, target))
        {
            if (!TerminatingOrDeleted(user))
                _fx.Stop(SWForceEffect.Lightning, user);

            return;
        }

        var source = user;
        var hit = new HashSet<EntityUid> { user };
        foreach (var amount in LightningDamage)
        {
            _beam.TryCreateBeam(source, target, "SWForceChainLightningBeam");
            var block = new HitByLightningEvent();
            RaiseLocalEvent(target, block);
            if (block.Cancelled)
                break;

            DealDamage(user, target, Heat, amount);
            hit.Add(target);
            source = target;
            if (amount == LightningDamage[^1] || TerminatingOrDeleted(source) || FindLightningTarget(user, source, hit) is not { } next)
                break;

            target = next;
        }
    }

    private EntityUid? FindLightningTarget(EntityUid user, EntityUid source, HashSet<EntityUid> hit)
    {
        const float jumpRange = 3f;
        var origin = _transform.GetMapCoordinates(source);
        EntityUid? nearest = null;
        var nearestDistance = float.PositiveInfinity;
        foreach (var (candidate, _) in _lookup.GetEntitiesInRange<MobStateComponent>(origin, jumpRange, LookupFlags.Uncontained))
        {
            if (hit.Contains(candidate) || !HasComp<DamageableComponent>(candidate) ||
                !CanReachMob(source, candidate, jumpRange) || !_blocker.CanAttack(user, candidate))
                continue;

            var distance = Vector2.DistanceSquared(origin.Position, _transform.GetMapCoordinates(candidate).Position);
            if (distance > nearestDistance || distance == nearestDistance && nearest is { } current &&
                candidate.CompareTo(current) >= 0)
                continue;

            nearest = candidate;
            nearestDistance = distance;
        }

        return nearest;
    }

    private bool IsStrangling(EntityUid user)
    {
        return TryComp<SWStrangulateAbilityComponent>(user, out var strangulate) && strangulate.CurrentTarget != null;
    }

    private void OnDrain(SWForceDrainEvent args)
    {
        var user = args.Performer;
        if (!CanTarget(args, 5f) || !_mobs.IsAlive(args.Target) || IsDroid(args.Target) ||
            !HasComp<DamageableComponent>(args.Target) || HasComp<SWBeingStrangulatedComponent>(args.Target) ||
            IsStrangling(user) || HasComp<SWForceDrainChannelComponent>(user))
            return;

        AddComp(user, new SWForceDrainChannelComponent
        {
            Origin = Transform(user).Coordinates,
            Target = args.Target,
            NextPulse = _timing.CurTime + TimeSpan.FromSeconds(1),
        });
        AddComp(user, new SWForceChannelingComponent { Immobilize = true });
        _audio.PlayPvs(DrainSound, user);
        _fx.Play(SWForceEffect.Drain, user, args.Target, 3f);
        args.Handled = true;
    }

    private void UpdateDrain(Entity<SWForceDrainChannelComponent> ent)
    {
        var user = ent.Owner;
        var channel = ent.Comp;
        var victim = channel.Target;
        if (!_mobs.IsAlive(user) || _containers.IsEntityInContainer(user) ||
            HasComp<StunnedComponent>(user) || HasComp<SWBeingStrangulatedComponent>(user) ||
            TryComp<SWForceImmobilizedComponent>(user, out var control) && control.Active ||
            !_blocker.CanConsciouslyPerformAction(user) || !CanReachMob(user, victim, 5f) || !_mobs.IsAlive(victim) ||
            IsDroid(victim) || HasComp<SWBeingStrangulatedComponent>(victim) ||
            !channel.Origin.TryDistance(EntityManager, Transform(user).Coordinates, out var movement) || movement > 0.15f)
        {
            FinishDrain(ent, true);
            return;
        }

        if (TryComp(victim, out DamageableComponent? damageable))
        {
            var target = (victim, damageable);
            while (channel.Pulses < 3 && _timing.CurTime >= channel.NextPulse && _mobs.IsAlive(victim))
            {
                channel.Pulses++;
                channel.NextPulse += TimeSpan.FromSeconds(1);
                var life = new DamageSpecifier { DamageDict = { [Cellular] = 12 } };
                var before = _damage.GetPositiveDamage(target).GetTotal();
                _damage.ChangeDamage(target, life, origin: user);
                var inflicted = _damage.GetPositiveDamage(target).GetTotal() - before;
                HealFromDrain(user, channel, inflicted);
            }
        }
        else
        {
            FinishDrain(ent, true);
            return;
        }

        if (channel.Pulses >= 3 || !_mobs.IsAlive(victim))
            FinishDrain(ent, channel.Pulses < 3);
    }

    private void HealFromDrain(EntityUid user, SWForceDrainChannelComponent channel, FixedPoint2 inflicted)
    {
        if (inflicted <= FixedPoint2.Zero || !TryComp(user, out DamageableComponent? damageable))
            return;

        var remaining = FixedPoint2.Min(inflicted / 2, 18 - channel.Healing);
        var caster = (user, damageable);
        var before = _damage.GetPositiveDamage(caster);
        var heal = new DamageSpecifier();
        foreach (var (type, damage) in before.DamageDict)
        {
            if (remaining <= FixedPoint2.Zero)
                break;

            var amount = FixedPoint2.Min(remaining, damage);
            heal.DamageDict[type] = -amount;
            remaining -= amount;
        }

        _damage.ChangeDamage(caster, heal,
            ignoreResistances: true, interruptsDoAfters: false, ignoreGlobalModifiers: true);
        var restored = before.GetTotal() - _damage.GetPositiveDamage(caster).GetTotal();
        channel.Healing += FixedPoint2.Max(FixedPoint2.Zero, restored);
    }

    private void FinishDrain(Entity<SWForceDrainChannelComponent> ent, bool interrupted)
    {
        if (interrupted && !TerminatingOrDeleted(ent.Comp.Target))
            _fx.Stop(SWForceEffect.Drain, ent.Comp.Target, ent);

        RemComp<SWForceChannelingComponent>(ent);
        RemComp(ent, ent.Comp);
    }

    public override void Update(float frameTime)
    {
        var feared = EntityQueryEnumerator<SWForceFearedComponent>();
        while (feared.MoveNext(out var victim, out var fear))
        {
            if (_timing.CurTime >= fear.ExpiresAt)
                RemComp(victim, fear);
        }

        var muffled = EntityQueryEnumerator<SWForceMuffledComponent>();
        while (muffled.MoveNext(out var victim, out var muffle))
        {
            if (_timing.CurTime >= muffle.ExpiresAt)
                RemComp(victim, muffle);
        }

        var charging = EntityQueryEnumerator<SWForceChargingComponent>();
        while (charging.MoveNext(out var caster, out var charge))
        {
            if (_timing.CurTime >= charge.Deadline)
                FinishCharge((caster, charge));
        }

        var draining = EntityQueryEnumerator<SWForceDrainChannelComponent>();
        while (draining.MoveNext(out var caster, out var drain))
            UpdateDrain((caster, drain));
    }
}

[RegisterComponent]
public sealed partial class SWForceChargingComponent : Component
{
    public EntityUid Target;
    public TimeSpan Deadline;
}

[RegisterComponent]
public sealed partial class SWForceDrainChannelComponent : Component
{
    public EntityCoordinates Origin;
    public EntityUid Target;
    public TimeSpan NextPulse;
    public int Pulses;
    public FixedPoint2 Healing;
}

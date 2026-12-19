using System.Numerics;
using Content.Shared._SW;
using Content.Shared._SW.ForceAbilities;
using Content.Shared._SW.TaskSystem;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Events;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Containers;

namespace Content.Server._SW.ForceAbilities;

public sealed partial class SWForceLightSystem
{
    private static readonly string[] ArmorDamageTypes = ["Blunt", "Slash", "Piercing", "Heat"];
    private static readonly TimeSpan MeditationPulse = TimeSpan.FromSeconds(0.2);
    private const float MeditationRadius = 7f;

    [Dependency] private readonly EntityLookupSystem _lookup = default!;

    private void InitializeSupport()
    {
        SubscribeLocalEvent<SWForceArmorComponent, SWAfterAllModifiersAppliedDamageModifyEvent>(OnArmorDamage);
        SubscribeLocalEvent<SWForceArmorComponent, ComponentRemove>(OnArmorRemoved);
        SubscribeLocalEvent<SWForceMeditatingComponent, MoveEvent>(OnMeditationMove);
        SubscribeLocalEvent<SWForceMeditatingComponent, DamageDealtEvent>(OnMeditationDamage);
        SubscribeLocalEvent<SWForceMeditatingComponent, MobStateChangedEvent>(OnMeditationMobState);
        SubscribeLocalEvent<SWForceMeditatingComponent, EntGotInsertedIntoContainerMessage>(OnMeditationInserted);
        SubscribeLocalEvent<SWForceMeditatingComponent, AttackAttemptEvent>(OnMeditationAttack);
        SubscribeLocalEvent<SWForceMeditatingComponent, ShotAttemptedEvent>(OnMeditationShoot);
        SubscribeLocalEvent<SWForceMeditatingComponent, InteractionAttemptEvent>(OnMeditationInteract);
        SubscribeLocalEvent<SWForceMeditatingComponent, ThrowAttemptEvent>(OnMeditationThrow);
        SubscribeLocalEvent<SWForceMeditatingComponent, ComponentRemove>(OnMeditationRemoved);
        SubscribeLocalEvent<SWForceInspiredComponent, SWForceGunSpreadEvent>(OnInspiredShot);
        SubscribeLocalEvent<SWForceInspiredComponent, BeforeStaminaDamageEvent>(OnInspiredStamina);
    }

    private void OnArmor(SWForceArmorEvent args)
    {
        var user = args.Performer;
        var target = args.Target;
        if (args.Handled || !CanCast(user) || !IsValidTarget(target) ||
            !HasComp<DamageableComponent>(target) || _mob.IsDead(target) ||
            HasComp<SWForceArmorComponent>(target))
            return;

        if (user != target && (!SameFaction(user, target) || !_interaction.InRangeUnobstructed(user, target, 5f)))
            return;

        var armor = AddComp<SWForceArmorComponent>(target);
        armor.Until = _timing.CurTime + TimeSpan.FromSeconds(8);
        _fx.Play(SWForceEffect.Armor, user, target, 8f);
        args.Handled = true;
    }

    private void OnArmorDamage(Entity<SWForceArmorComponent> ent, ref SWAfterAllModifiersAppliedDamageModifyEvent args)
    {
        if (_timing.CurTime >= ent.Comp.Until || ent.Comp.Remaining <= 0)
            return;

        var damage = args.Damage.Clone();
        var previous = ent.Comp.Remaining;
        foreach (var type in ArmorDamageTypes)
        {
            if (!damage.DamageDict.TryGetValue(type, out var value) || value <= 0)
                continue;

            var absorbed = FixedPoint2.Min(ent.Comp.Remaining, value);
            damage.DamageDict[type] = value - absorbed;
            ent.Comp.Remaining -= absorbed;

            if (ent.Comp.Remaining <= 0)
                break;
        }

        if (ent.Comp.Remaining == previous)
            return;

        damage.TrimZeros();
        args.Damage = damage;
        _fx.Play(SWForceEffect.ArmorHit, ent, ent);

        if (ent.Comp.Remaining <= 0)
            RemComp(ent, ent.Comp);
    }

    private void OnArmorRemoved(Entity<SWForceArmorComponent> ent, ref ComponentRemove args)
    {
        if (!TerminatingOrDeleted(ent))
            _fx.Stop(SWForceEffect.Armor, ent);
    }

    private void OnMeditation(SWForceMeditationEvent args)
    {
        var user = args.Performer;
        if (args.Handled || !CanCast(user))
            return;

        var meditation = AddComp<SWForceMeditatingComponent>(user);
        meditation.Until = _timing.CurTime + TimeSpan.FromSeconds(15);
        _fx.Play(SWForceEffect.Meditation, user, user, 15f);
        PulseMeditation((user, meditation));
        args.Handled = true;
    }

    private void OnMeditationMove(Entity<SWForceMeditatingComponent> ent, ref MoveEvent args)
    {
        if (args.NewPosition != args.OldPosition)
            RemComp(ent, ent.Comp);
    }

    private void OnMeditationDamage(Entity<SWForceMeditatingComponent> ent, ref DamageDealtEvent args)
    {
        if (args.Damage.GetTotal() >= 5)
            RemComp(ent, ent.Comp);
    }

    private void OnMeditationMobState(Entity<SWForceMeditatingComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            RemComp(ent, ent.Comp);
    }

    private void OnMeditationInserted(Entity<SWForceMeditatingComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        RemComp(ent, ent.Comp);
    }

    private void OnMeditationAttack(Entity<SWForceMeditatingComponent> ent, ref AttackAttemptEvent args) => args.Cancel();
    private void OnMeditationShoot(Entity<SWForceMeditatingComponent> ent, ref ShotAttemptedEvent args) => args.Cancel();
    private void OnMeditationThrow(Entity<SWForceMeditatingComponent> ent, ref ThrowAttemptEvent args) => args.Cancel();

    private void OnMeditationInteract(Entity<SWForceMeditatingComponent> ent, ref InteractionAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnMeditationRemoved(Entity<SWForceMeditatingComponent> ent, ref ComponentRemove args)
    {
        if (!TerminatingOrDeleted(ent))
            _fx.Stop(SWForceEffect.Meditation, ent);

        foreach (var ally in ent.Comp.Allies)
            RemoveInspiration(ally, ent);
    }

    private void OnInspiredShot(Entity<SWForceInspiredComponent> ent, ref SWForceGunSpreadEvent args)
    {
        if (HasInspiration(ent))
            args.Multiplier *= 0.75f;
    }

    private void OnInspiredStamina(Entity<SWForceInspiredComponent> ent, ref BeforeStaminaDamageEvent args)
    {
        if (args.Value > 0 && HasInspiration(ent))
            args.Value *= 0.7f;
    }

    private bool InMeditationRange(EntityUid caster, EntityUid ally)
    {
        var from = _transform.GetMapCoordinates(caster);
        var to = _transform.GetMapCoordinates(ally);
        return from.MapId == to.MapId &&
            Vector2.DistanceSquared(from.Position, to.Position) <= MeditationRadius * MeditationRadius &&
            (caster == ally || _interaction.InRangeUnobstructed(caster, ally, MeditationRadius));
    }

    public bool HasInspiration(Entity<SWForceInspiredComponent> ent)
    {
        foreach (var caster in ent.Comp.Sources)
        {
            if (TryComp<SWForceMeditatingComponent>(caster, out var meditation) &&
                !TerminatingOrDeleted(caster) && _timing.CurTime < meditation.Until &&
                (caster == ent.Owner || SameFaction(caster, ent)) && IsValidTarget(ent) && InMeditationRange(caster, ent))
                return true;
        }

        return false;
    }

    private void PulseMeditation(Entity<SWForceMeditatingComponent> ent)
    {
        var now = _timing.CurTime;
        ent.Comp.NextPulse = now + MeditationPulse;
        foreach (var ally in ent.Comp.Allies)
        {
            if (!IsValidTarget(ally) || !_mob.IsAlive(ally) ||
                (ent.Owner != ally && !SameFaction(ent, ally)) || !InMeditationRange(ent, ally))
                RemoveInspiration(ally, ent);
        }

        ent.Comp.Allies.RemoveWhere(ally => !TryComp<SWForceInspiredComponent>(ally, out var inspired) ||
            !inspired.Sources.Contains(ent));

        Inspire(ent, ent);
        foreach (var (uid, _) in _lookup.GetEntitiesInRange<SWFactionMemberComponent>(
            _transform.GetMapCoordinates(ent), MeditationRadius))
        {
            if (uid != ent.Owner && IsValidTarget(uid) && _mob.IsAlive(uid) &&
                SameFaction(ent, uid) && InMeditationRange(ent, uid))
                Inspire(ent, uid);
        }
    }

    private void Inspire(Entity<SWForceMeditatingComponent> caster, EntityUid ally)
    {
        if (!caster.Comp.Allies.Add(ally))
            return;

        var inspired = EnsureComp<SWForceInspiredComponent>(ally);
        inspired.Sources.Add(caster);
        if (inspired.Sources.Count == 1 && caster.Owner != ally)
            _fx.Play(SWForceEffect.Inspire, caster, ally);
    }

    private void RemoveInspiration(EntityUid ally, EntityUid caster)
    {
        if (TerminatingOrDeleted(ally) || !TryComp<SWForceInspiredComponent>(ally, out var inspired))
            return;

        inspired.Sources.Remove(caster);
        if (inspired.Sources.Count == 0)
            RemComp(ally, inspired);
    }

    private void UpdateSupport()
    {
        var now = _timing.CurTime;
        var shields = EntityQueryEnumerator<SWForceArmorComponent>();
        while (shields.MoveNext(out var uid, out var armor))
        {
            if (now >= armor.Until)
                RemComp(uid, armor);
        }

        var meditations = EntityQueryEnumerator<SWForceMeditatingComponent>();
        while (meditations.MoveNext(out var uid, out var meditation))
        {
            if (now >= meditation.Until)
                RemComp(uid, meditation);
            else if (now >= meditation.NextPulse)
                PulseMeditation((uid, meditation));
        }
    }
}

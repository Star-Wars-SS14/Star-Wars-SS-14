using Content.Shared._SW.Droids;
using Content.Shared._SW.ForceAbilities;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Strip.Components;
using Content.Shared.Tag;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.ForceAbilities;

public sealed partial class SWForceLightSystem
{
    private static readonly ProtoId<TagPrototype> ForceUser = "ForceUser";
    private static readonly TimeSpan ImmobilizationResistance = TimeSpan.FromSeconds(5);

    [Dependency] private readonly TagSystem _tags = default!;
    [Dependency] private readonly SharedUserInterfaceSystem _ui = default!;

    private void InitializeControl()
    {
        SubscribeLocalEvent<MobStateComponent, SWForceStasisDoAfterEvent>(OnStasisComplete);
        SubscribeLocalEvent<SWForceImmobilizedComponent, UpdateCanMoveEvent>(OnImmobilizedMove);
        SubscribeLocalEvent<SWForceImmobilizedComponent, ShotAttemptedEvent>(OnImmobilizedShoot);
        SubscribeLocalEvent<SWForceImmobilizedComponent, AttackAttemptEvent>(OnImmobilizedAttack);
        SubscribeLocalEvent<SWForceImmobilizedComponent, InteractionAttemptEvent>(OnImmobilizedInteract);
        SubscribeLocalEvent<SWForceImmobilizedComponent, GettingInteractedWithAttemptEvent>(OnImmobilizedTargetInteract);
        SubscribeLocalEvent<SWForceImmobilizedComponent, UseAttemptEvent>(OnImmobilizedUse);
        SubscribeLocalEvent<SWForceImmobilizedComponent, BoundUserInterfaceMessageAttempt>(OnImmobilizedStripUi);
        SubscribeLocalEvent<SWForceImmobilizedComponent, DamageDealtEvent>(OnImmobilizedDamage);
        SubscribeLocalEvent<SWForceImmobilizedComponent, ComponentRemove>(OnImmobilizedRemove);
    }

    private void OnStunDroid(SWForceStunDroidEvent args)
    {
        var user = args.Performer;
        var target = args.Target;
        if (args.Handled || !CanCast(user) || !IsValidTarget(target) ||
            !HasComp<SWDroidCommandableComponent>(target) || !_mob.IsAlive(target) ||
            HasComp<SWForceImmobilizedComponent>(target) || !_interaction.InRangeUnobstructed(user, target, 7f))
            return;

        Immobilize(target, 6f, false);
        _fx.Play(SWForceEffect.StunDroid, user, target, 6f);
        args.Handled = true;
    }

    private bool CanStasis(EntityUid user, EntityUid target)
    {
        return target != user && CanCast(user) && IsValidTarget(target) && _mob.IsAlive(target) &&
            !_tags.HasTag(target, ForceUser) && !HasComp<SWDroidCommandableComponent>(target) &&
            !HasComp<SWForceImmobilizedComponent>(target) && _interaction.InRangeUnobstructed(user, target, 6f);
    }

    private void OnStasis(SWForceStasisEvent args)
    {
        if (args.Handled || !CanStasis(args.Performer, args.Target))
            return;

        var doAfter = new DoAfterArgs(EntityManager, args.Performer, TimeSpan.FromSeconds(1),
            new SWForceStasisDoAfterEvent(), args.Performer, target: args.Target)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
        };
        args.Handled = _doAfter.TryStartDoAfter(doAfter);
    }

    private void OnStasisComplete(Entity<MobStateComponent> ent, ref SWForceStasisDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target || !CanStasis(ent, target))
            return;

        Immobilize(target, 5f, true);
        _fx.Play(SWForceEffect.Stasis, ent, target, 5f);
        args.Handled = true;
    }

    private void Immobilize(EntityUid target, float seconds, bool stasis)
    {
        var component = AddComp<SWForceImmobilizedComponent>(target);
        component.Stasis = stasis;
        component.Until = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        _blocker.UpdateCanMove(target);

        if (stasis)
            _ui.CloseUi(target, StrippingUiKey.Key);
    }

    private void OnImmobilizedMove(Entity<SWForceImmobilizedComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.Active)
            args.Cancel();
    }

    private void OnImmobilizedShoot(Entity<SWForceImmobilizedComponent> ent, ref ShotAttemptedEvent args)
    {
        if (ent.Comp.Active)
            args.Cancel();
    }

    private void OnImmobilizedAttack(Entity<SWForceImmobilizedComponent> ent, ref AttackAttemptEvent args)
    {
        if (ent.Comp is { Active: true, Stasis: true })
            args.Cancel();
    }

    private void OnImmobilizedInteract(Entity<SWForceImmobilizedComponent> ent, ref InteractionAttemptEvent args)
    {
        if (ent.Comp is { Active: true, Stasis: true })
            args.Cancelled = true;
    }

    private void OnImmobilizedTargetInteract(Entity<SWForceImmobilizedComponent> ent, ref GettingInteractedWithAttemptEvent args)
    {
        if (ent.Comp is { Active: true, Stasis: true })
            args.Cancelled = true;
    }

    private void OnImmobilizedUse(Entity<SWForceImmobilizedComponent> ent, ref UseAttemptEvent args)
    {
        if (ent.Comp is { Active: true, Stasis: true })
            args.Cancel();
    }

    private void OnImmobilizedStripUi(Entity<SWForceImmobilizedComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (ent.Comp is { Active: true, Stasis: true } && args.UiKey is StrippingUiKey.Key)
            args.Cancel();
    }

    private void OnImmobilizedDamage(Entity<SWForceImmobilizedComponent> ent, ref DamageDealtEvent args)
    {
        if (ent.Comp is { Active: true, Stasis: true } && args.Damage.AnyPositive())
            ReleaseImmobilization(ent);
    }

    private void ReleaseImmobilization(Entity<SWForceImmobilizedComponent> ent)
    {
        // Prevent another caster from immediately reapplying the effect.
        ent.Comp.Active = false;
        ent.Comp.Until = _timing.CurTime + ImmobilizationResistance;
        _blocker.UpdateCanMove(ent);

        if (ent.Comp.Stasis)
            _fx.Stop(SWForceEffect.Stasis, ent);
    }

    private void OnImmobilizedRemove(Entity<SWForceImmobilizedComponent> ent, ref ComponentRemove args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        _blocker.UpdateCanMove(ent);
        if (ent.Comp is { Stasis: true, Active: true })
            _fx.Stop(SWForceEffect.Stasis, ent);
    }

    private void UpdateControl()
    {
        var query = EntityQueryEnumerator<SWForceImmobilizedComponent>();
        while (query.MoveNext(out var uid, out var component))
        {
            if (_timing.CurTime < component.Until)
                continue;

            if (component.Active)
                ReleaseImmobilization((uid, component));
            else
                RemComp(uid, component);
        }
    }
}

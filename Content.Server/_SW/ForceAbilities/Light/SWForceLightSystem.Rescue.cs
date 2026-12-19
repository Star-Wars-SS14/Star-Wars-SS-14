using System.Numerics;
using Content.Shared._SW.ForceAbilities;
using Content.Shared.Buckle.Components;
using Content.Shared.Gravity;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.ForceAbilities;

public sealed partial class SWForceLightSystem
{
    private static readonly EntProtoId RescueConsent = "SWForceAcceptRescue";
    private const float RescueRange = 8f;
    private const float RescueSpeed = 14f;

    [Dependency] private readonly SharedGravitySystem _gravity = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;
    [Dependency] private readonly PullingSystem _pulling = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly ThrowingSystem _throwing = default!;

    private void InitializeRescue()
    {
        SubscribeLocalEvent<SWForceRescueOfferComponent, ComponentRemove>(OnRescueOfferRemoved);
        SubscribeLocalEvent<SWForceRescueDriftComponent, UpdateCanMoveEvent>(OnRescueDriftMove);
        SubscribeLocalEvent<SWForceRescueDriftComponent, ComponentRemove>(OnRescueDriftRemoved);
    }

    private void OnRescue(SWForceRescueEvent args)
    {
        var user = args.Performer;
        var target = args.Target;
        if (args.Handled || !CanRescue(user, target) || HasComp<SWForceRescueOfferComponent>(target))
            return;

        if (!_mob.IsAlive(target) || !_blocker.CanConsciouslyPerformAction(target))
        {
            args.Handled = PullAlly(user, target);
            return;
        }

        if (_actions.AddAction(target, RescueConsent) is not { } consent)
            return;

        var offer = AddComp<SWForceRescueOfferComponent>(target);
        offer.Source = user;
        offer.Action = consent;
        offer.Until = _timing.CurTime + TimeSpan.FromSeconds(5);
        _popup.PopupEntity(Loc.GetString("sw-force-rescue-offer"), target, target);
        args.Handled = true;
    }

    private void OnAcceptRescue(SWForceAcceptRescueEvent args)
    {
        var target = args.Performer;
        if (args.Handled || !TryComp<SWForceRescueOfferComponent>(target, out var offer) ||
            args.Action.Owner != offer.Action || _timing.CurTime >= offer.Until)
            return;

        // The ActionsSystem still uses the action entity until this event returns.
        offer.Until = _timing.CurTime;
        args.Handled = CanRescue(offer.Source, target) && PullAlly(offer.Source, target);
    }

    private bool CanRescue(EntityUid user, EntityUid target)
    {
        return user != target && CanCast(user) && IsValidTarget(target) && !_mob.IsDead(target) &&
            SameFaction(user, target) && !Transform(target).Anchored &&
            !(TryComp<BuckleComponent>(target, out var buckle) && buckle.Buckled) &&
            !HasComp<SWForceRescueDriftComponent>(target) &&
            !(TryComp<SWForceImmobilizedComponent>(target, out var frozen) && frozen.Active) &&
            TryComp<PhysicsComponent>(target, out var body) && body.CanCollide &&
            (body.BodyType & (BodyType.Dynamic | BodyType.KinematicController)) != 0 &&
            _interaction.InRangeUnobstructed(user, target, RescueRange);
    }

    private bool PullAlly(EntityUid user, EntityUid target)
    {
        var source = _transform.GetMapCoordinates(target);
        var destination = _transform.GetMapCoordinates(user);
        var displacement = destination.Position - source.Position;
        var length = displacement.Length();
        if (length <= 0.85f)
            return false;

        var direction = displacement / length;
        var distance = length - 0.8f;
        var ray = new CollisionRay(source.Position, direction, (int) CollisionGroup.MobMask);
        foreach (var hit in _physics.IntersectRay(source.MapId, ray, distance, ignoredEnt: target, returnOnFirstHit: false))
        {
            if (hit.HitEntity != user)
                distance = Math.Min(distance, hit.Distance - 0.4f);
        }

        if (distance <= 0.05f)
            return false;

        if (TryComp<PullableComponent>(target, out var pullable) && pullable.BeingPulled &&
            !_pulling.TryStopPull(target, pullable))
            return false;

        if (_gravity.IsWeightless(target))
        {
            var drift = AddComp<SWForceRescueDriftComponent>(target);
            drift.Destination = new MapCoordinates(source.Position + direction * distance, source.MapId);
            drift.Direction = direction;
            drift.Until = _timing.CurTime + TimeSpan.FromSeconds(1);
            _blocker.UpdateCanMove(target);
            SetRescueVelocity(target, Comp<PhysicsComponent>(target), direction * Math.Min(RescueSpeed, distance * 10f));
        }
        else if (!_throwing.TryThrow(target, direction * distance, baseThrowSpeed: RescueSpeed, compensateFriction: true,
                     recoil: false, animated: false, playSound: false, doSpin: false))
        {
            return false;
        }

        _fx.Play(SWForceEffect.Rescue, user, target, 0.7f);
        return true;
    }

    private void OnRescueOfferRemoved(Entity<SWForceRescueOfferComponent> ent, ref ComponentRemove args)
    {
        if (!TerminatingOrDeleted(ent))
            _actions.RemoveAction(ent.Comp.Action);
    }

    private void SetRescueVelocity(EntityUid target, PhysicsComponent body, Vector2 velocity)
    {
        var localVelocity = body.LinearVelocity + velocity - _physics.GetMapLinearVelocity(target, body);
        _physics.SetLinearVelocity(target, localVelocity, body: body);
    }

    private void OnRescueDriftMove(Entity<SWForceRescueDriftComponent> ent, ref UpdateCanMoveEvent args) => args.Cancel();

    private void OnRescueDriftRemoved(Entity<SWForceRescueDriftComponent> ent, ref ComponentRemove args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        if (TryComp<PhysicsComponent>(ent, out var body))
            _physics.SetLinearVelocity(ent, Vector2.Zero, body: body);

        _blocker.UpdateCanMove(ent);
    }

    private void UpdateRescue(float frameTime)
    {
        var query = EntityQueryEnumerator<SWForceRescueOfferComponent>();
        while (query.MoveNext(out var uid, out var offer))
        {
            if (_timing.CurTime >= offer.Until || TerminatingOrDeleted(offer.Source))
                RemComp(uid, offer);
        }

        var drifts = EntityQueryEnumerator<SWForceRescueDriftComponent, PhysicsComponent>();
        while (drifts.MoveNext(out var uid, out var drift, out var body))
        {
            var current = _transform.GetMapCoordinates(uid);
            var remaining = Vector2.Dot(drift.Destination.Position - current.Position, drift.Direction);
            if (_timing.CurTime >= drift.Until || current.MapId != drift.Destination.MapId || remaining <= 0.03f ||
                !IsValidTarget(uid) || Transform(uid).Anchored || !body.CanCollide)
            {
                RemComp(uid, drift);
                continue;
            }

            SetRescueVelocity(uid, body, drift.Direction * Math.Min(RescueSpeed, remaining / Math.Max(frameTime, 0.001f)));
        }
    }
}

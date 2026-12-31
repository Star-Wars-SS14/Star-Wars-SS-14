using Content.Shared._SW;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Robust.Shared.Map;
using Robust.Shared.Physics.Systems;
using System.Numerics;
using Robust.Shared.Containers;
using Content.Shared.Verbs;
using Robust.Shared.Utility;
using Robust.Shared.Player;
using Content.Shared.Stunnable;
using Content.Server.Actions;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Server._SW.Unpickuppable;
using Content.Shared._SW.ForceAbilities;
using Content.Shared._SW.SaberEffects;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Audio.Systems;
using Content.Shared._SW.Vehicle;
using Content.Shared.Mech.Components;

namespace Content.Server._SW;
public sealed partial class ForceAbilityDistanceInteractSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _handsSystem = default!;
    [Dependency] private SharedInteractionSystem _interactionSystem = default!;
    [Dependency] private SharedPhysicsSystem _physicsSystem = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private ActionsSystem _actionsSystem = default!;
    [Dependency] private ThrownItemSystem _thrownItemSystem = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    public override void Initialize()
    {
        SubscribeLocalEvent<ForceAbilityDistanceInteractComponent, ComponentInit>(OnCompInit);
        SubscribeLocalEvent<ForceAbilityDistanceInteractComponent, ComponentShutdown>(OnCompShutdown);
        SubscribeLocalEvent<BeingAttractedByForceComponent, EntGotInsertedIntoContainerMessage>(OnAttractedObjectGetInserted);
        SubscribeLocalEvent<BeingAttractedByForceComponent, ComponentShutdown>(OnAttractionShutdown);
        SubscribeLocalEvent<BeingMovedByForceComponent, EntGotInsertedIntoContainerMessage>(OnMovedObjectGetInserted);
        SubscribeLocalEvent<ForceAbilityDistanceInteractComponent, AttractByForceRequestedEvent>(OnAttractRequested);
    }

    private void OnCompInit(Entity<ForceAbilityDistanceInteractComponent> ent, ref ComponentInit args)
    {
        if (ent.Comp.GrantAttractAction)
            _actionsSystem.AddAction(ent.Owner, ent.Comp.ActionAttractPrototype);
    }

    private void OnCompShutdown(Entity<ForceAbilityDistanceInteractComponent> ent, ref ComponentShutdown args)
    {
        StopAttractingByForce(ent.Owner, ent.Comp);
    }

    private void OnAttractRequested(Entity<ForceAbilityDistanceInteractComponent> ent, ref AttractByForceRequestedEvent args)
    {
        StartAttractingByForce(args.Performer, args.Target, ent.Comp);
        args.Handled = true;
    }

    private void OnMovedObjectGetInserted(Entity<BeingMovedByForceComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        StopMovingObjectByForce(ent.Owner);
    }
    private void StopMovingObjectByForce(EntityUid objectToMove)
    {
        if (!TryComp<BeingMovedByForceComponent>(objectToMove, out var comp) || comp.ForceUserMover == null)
        {
            return;
        }

        RaiseLocalEvent(objectToMove, new StopMovingByForceEvent(comp.ForceUserMover.Value));
    }
    private void OnAttractedObjectGetInserted(Entity<BeingAttractedByForceComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        if (ent.Comp.User == null)
        {
            return;
        }
        if (TryComp<ForceAbilityDistanceInteractComponent>(ent.Comp.User.Value, out var userComp) &&
            userComp.CurrentAttractingItem == ent.Owner)
            StopAttractingByForce(ent.Comp.User.Value, userComp);
    }

    private void OnAttractionShutdown(Entity<BeingAttractedByForceComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.User is not { } user ||
            !TryComp<ForceAbilityDistanceInteractComponent>(user, out var userComp) ||
            userComp.CurrentAttractingItem != ent.Owner)
            return;

        StopAttractingByForce(user, userComp, ent.Comp, attractionShuttingDown: true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<ForceAbilityDistanceInteractComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (HasComp<KnockedDownComponent>(uid))
            {
                StopAttractingByForce(uid, comp);
                continue;
            }

            if (comp.IsAttracting && comp.CurrentAttractingItem != null)
            {
                if (TerminatingOrDeleted(comp.CurrentAttractingItem.Value))
                {
                    StopAttractingByForce(uid, comp);
                    continue;
                }

                if (!TryComp<BeingAttractedByForceComponent>(comp.CurrentAttractingItem.Value, out var attracted) ||
                    attracted.User != uid)
                {
                    StopAttractingByForce(uid, comp);
                    continue;
                }

                MapCoordinates usercords = _transformSystem.GetMapCoordinates(uid);
                MapCoordinates targetcords = _transformSystem.GetMapCoordinates(comp.CurrentAttractingItem.Value);
                if (_interactionSystem.InRangeUnobstructed(usercords, comp.CurrentAttractingItem.Value, range: 100f) &&
                    (usercords.Position - targetcords.Position).Length() >= SharedInteractionSystem.InteractionRange)
                {
                    _physicsSystem.SetLinearVelocity(comp.CurrentAttractingItem.Value, (usercords.Position - targetcords.Position).Normalized() * comp.AttractByForceSpeed);
                }
                else
                {
                    var item = comp.CurrentAttractingItem.Value;
                    var returnToAnyHand = comp.ReturnToAnyHand;
                    var flightId = TryComp<SWSaberFlightComponent>(item, out var flight) && flight.Returning
                        ? flight.FlightId
                        : 0;
                    if ((usercords.Position - targetcords.Position).Length() < SharedInteractionSystem.InteractionRange &&
                        TryComp<SWSwordThrowableComponent>(item, out var sword) &&
                        TryComp<ThrownItemComponent>(item, out var thrown))
                    {
                        returnToAnyHand |= sword.ReturnToAnyHand;

                        if (sword.OwnsThrowPickupBlock)
                        {
                            // Transfer the throw-owned pickup block to the attraction before its cleanup.
                            _thrownItemSystem.StopThrow(item, thrown);
                        }
                    }
                    StopAttractingByForce(uid, comp);
                    if ((usercords.Position - targetcords.Position).Length() >= SharedInteractionSystem.InteractionRange)
                        continue;

                    var pickedUp = returnToAnyHand
                        ? _handsSystem.TryPickupAnyHand(uid, item)
                        : _handsSystem.TryPickup(uid, item);
                    if (pickedUp && flightId != 0)
                        RaiseNetworkEvent(new SWSaberCaughtEvent(GetNetEntity(item), GetNetEntity(uid), flightId),
                            Filter.Pvs(uid, entityManager: EntityManager));
                }
            }
        }
    }

    public void StartAttractingByForce(
        EntityUid forceUser,
        EntityUid target,
        ForceAbilityDistanceInteractComponent? comp = null,
        bool returnToAnyHand = false)
    {
        if (!TryComp(forceUser, out comp))
        {
            return;
        }

        if (HasComp<KnockedDownComponent>(forceUser)) {
            return;
        }

        if (!HasComp<ItemComponent>(target) ||
            HasComp<SWVehicleComponent>(target) ||
            HasComp<MechComponent>(target))
        {
            return;
        }

        if (comp.IsAttracting && comp.CurrentAttractingItem == target &&
            TryComp<BeingAttractedByForceComponent>(target, out var currentAttraction) && currentAttraction.User == forceUser)
        {
            comp.ReturnToAnyHand |= returnToAnyHand;
            MarkSaberFlightReturning(target);
            return;
        }

        if (comp.CurrentAttractingItem != null)
            StopAttractingByForce(forceUser, comp);

        if (TryComp<BeingAttractedByForceComponent>(target, out var existing) && existing.User != forceUser)
        {
            if (existing.User is { } previousUser &&
                TryComp<ForceAbilityDistanceInteractComponent>(previousUser, out var previousComp) &&
                previousComp.CurrentAttractingItem == target)
                StopAttractingByForce(previousUser, previousComp, existing, preserveSaberFlight: true);
        }

        comp.IsAttracting = true;
        comp.CurrentAttractingItem = target;
        comp.ReturnToAnyHand = returnToAnyHand;
        var attraction = EnsureComp<BeingAttractedByForceComponent>(target);
        attraction.User = forceUser;
        attraction.OwnsPickupBlock |= !HasComp<SWUnpickuppableComponent>(target);
        EnsureComp<SWUnpickuppableComponent>(target);
        MarkSaberFlightReturning(target);
    }

    private void MarkSaberFlightReturning(EntityUid target)
    {
        if (!TryComp<SWSaberFlightComponent>(target, out var flight) || flight.Returning)
            return;

        flight.Returning = true;
        Dirty(target, flight);
        if (TryComp<MeleeWeaponComponent>(target, out var melee))
            _audio.PlayPvs(melee.SwingSound, target);
    }

    public void StopAttractingByForce(EntityUid user, ForceAbilityDistanceInteractComponent? comp = null)
    {
        if (comp == null)
        {
            comp = CompOrNull<ForceAbilityDistanceInteractComponent>(user);
            if (comp == null)
            {
                return;
            }
        }

        if (comp.CurrentAttractingItem == null)
        {
            return;
        }

        StopAttractingByForce(user, comp, CompOrNull<BeingAttractedByForceComponent>(comp.CurrentAttractingItem.Value));
    }

    private void StopAttractingByForce(EntityUid user, ForceAbilityDistanceInteractComponent comp,
        BeingAttractedByForceComponent? attracted, bool attractionShuttingDown = false, bool preserveSaberFlight = false)
    {
        var item = comp.CurrentAttractingItem!.Value;
        comp.IsAttracting = false;
        comp.CurrentAttractingItem = null;
        comp.ReturnToAnyHand = false;
        if (TerminatingOrDeleted(item) ||
            attracted == null || attracted.User != user)
            return;

        _physicsSystem.SetLinearVelocity(item, Vector2.Zero);
        if (!preserveSaberFlight)
            RemComp<SWSaberFlightComponent>(item);
        if (!attractionShuttingDown)
            RemComp<BeingAttractedByForceComponent>(item);
        if (attracted.OwnsPickupBlock)
            RemComp<SWUnpickuppableComponent>(item);
    }
}

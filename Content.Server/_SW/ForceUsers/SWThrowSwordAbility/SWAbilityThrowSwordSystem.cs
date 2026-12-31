using Content.Shared.Actions;
using Content.Shared.Throwing;
using Robust.Shared.Physics.Systems;
using Content.Shared._SW;
using Content.Server.Hands.Systems;
using Content.Shared.Item;
using Content.Server._SW.Unpickuppable;
using Content.Shared._SW.SaberEffects;
using Content.Shared._SW.ForceAbilities;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;
using Robust.Shared.Audio.Systems;
using Content.Shared.Weapons.Melee;

namespace Content.Server._SW;

public sealed partial class SWAbilityThrowSwordSystem : EntitySystem
{
    [Dependency] private ForceAbilityDistanceInteractSystem _force = default!;
    [Dependency] private SharedPhysicsSystem _physicsSystem = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    private uint _nextFlightId;
    private static readonly ProtoId<TagPrototype> SaberTag = "SWEnergySwordTag";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWSwordThrowableComponent, LandEvent>(OnLand);
        SubscribeLocalEvent<SWSwordThrowableComponent, ThrownEvent>(OnThrown);
        SubscribeLocalEvent<SWSwordThrowableComponent, StopThrowEvent>(OnStopThrow);
        SubscribeLocalEvent<SWSaberFlightComponent, ItemToggledEvent>(OnToggled);
    }

    private void OnThrown(Entity<SWSwordThrowableComponent> ent, ref ThrownEvent args)
    {
        if (args.User is not { } user || !HasComp<SWAbilityThrowSwordComponent>(user))
            return;

        ent.Comp.OwnsThrowPickupBlock |= !HasComp<SWUnpickuppableComponent>(ent.Owner);
        EnsureComp<SWUnpickuppableComponent>(ent.Owner);

        if (!_tag.HasTag(ent.Owner, SaberTag) || !_toggle.IsActivated(ent.Owner))
            return;

        var flight = EnsureComp<SWSaberFlightComponent>(ent.Owner);
        flight.Returning = false;
        _nextFlightId = unchecked(_nextFlightId + 1);
        if (_nextFlightId == 0)
            _nextFlightId = 1;
        flight.FlightId = _nextFlightId;
        Dirty(ent.Owner, flight);
        if (TryComp<MeleeWeaponComponent>(ent.Owner, out var melee))
            _audio.PlayPvs(melee.SwingSound, ent.Owner);
    }

    private void OnStopThrow(Entity<SWSwordThrowableComponent> ent, ref StopThrowEvent args)
    {
        ReleaseThrowPickupBlock(ent);
        if (TryComp<SWSaberFlightComponent>(ent.Owner, out var flight) && !flight.Returning)
            RemComp<SWSaberFlightComponent>(ent.Owner);
    }

    private void OnToggled(Entity<SWSaberFlightComponent> ent, ref ItemToggledEvent args)
    {
        if (!args.Activated)
            RemComp<SWSaberFlightComponent>(ent.Owner);
    }

    private void OnLand(Entity<SWSwordThrowableComponent> ent, ref LandEvent args)
    {
        ReleaseThrowPickupBlock(ent);
        if (args.User == null)
        {
            RemComp<SWSaberFlightComponent>(ent.Owner);
            return;
        }
        _force.StartAttractingByForce(args.User.Value, ent.Owner, returnToAnyHand: ent.Comp.ReturnToAnyHand);
        if (HasComp<SWSaberFlightComponent>(ent.Owner) &&
            (!TryComp<BeingAttractedByForceComponent>(ent.Owner, out var attracted) ||
             attracted.User is not { } attractingUser ||
             !TryComp<ForceAbilityDistanceInteractComponent>(attractingUser, out var forceUser) ||
             !forceUser.IsAttracting || forceUser.CurrentAttractingItem != ent.Owner))
            RemComp<SWSaberFlightComponent>(ent.Owner);
        _physicsSystem.ApplyAngularImpulse(ent.Owner, 2f);
    }
    private void ReleaseThrowPickupBlock(Entity<SWSwordThrowableComponent> ent)
    {
        if (!ent.Comp.OwnsThrowPickupBlock)
            return;

        ent.Comp.OwnsThrowPickupBlock = false;
        if (TryComp<BeingAttractedByForceComponent>(ent.Owner, out var attraction))
            attraction.OwnsPickupBlock = true;
        else
            RemComp<SWUnpickuppableComponent>(ent.Owner);
    }

}

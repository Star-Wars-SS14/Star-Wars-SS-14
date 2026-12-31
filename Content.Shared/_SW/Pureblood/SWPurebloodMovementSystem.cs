using Content.Shared.Damage.Events;
using Content.Shared.Damage.Systems;
using Content.Shared.Movement.Systems;

namespace Content.Shared._SW.Pureblood;

public sealed class SWPurebloodMovementSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWPurebloodComponent, ModifySlowOnDamageSpeedEvent>(OnInjurySpeed);
        SubscribeLocalEvent<SWPurebloodComponent, RefreshMovementSpeedModifiersEvent>(OnMovement);
        SubscribeLocalEvent<SWPurebloodComponent, BeforeStaminaDamageEvent>(OnStaminaDamage);
    }

    private void OnStaminaDamage(Entity<SWPurebloodComponent> ent, ref BeforeStaminaDamageEvent args)
    {
        if (ent.Comp.Phase == SWPurebloodPhase.Rage && args.Value > 0f)
            args.Value *= Math.Clamp(ent.Comp.StaminaDamageMultiplier, 0f, 1f);
    }

    private void OnInjurySpeed(Entity<SWPurebloodComponent> ent, ref ModifySlowOnDamageSpeedEvent args)
    {
        if (ent.Comp.Phase == SWPurebloodPhase.Rage && args.Speed < 1f)
            args.Speed += (1f - args.Speed) * Math.Clamp(ent.Comp.InjuryCompensation, 0f, 1f);
    }

    private void OnMovement(Entity<SWPurebloodComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.Phase == SWPurebloodPhase.Exhaustion)
            args.ModifySpeed(ent.Comp.ExhaustionSpeed, ent.Comp.ExhaustionSpeed);
    }
}

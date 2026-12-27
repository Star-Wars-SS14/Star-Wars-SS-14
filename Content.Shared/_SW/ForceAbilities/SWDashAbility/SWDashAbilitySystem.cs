using Content.Shared.Actions;
using Content.Shared.Movement.Systems;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared._SW.ForceAbilities;

public sealed partial class SWDashAbilitySystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private IGameTiming _gameTiming = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeedModifierSystem = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWDashAbilityComponent, ComponentInit>(OnCompInit);
        SubscribeLocalEvent<SWDashAbilityComponent, DashRequestedEvent>(OnTryDash);
        SubscribeLocalEvent<SWDashAbilityComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshMovement);
        SubscribeLocalEvent<SWDashAbilityComponent, AfterAutoHandleStateEvent>(OnAfterAutoHandleState);
    }

    private void OnRefreshMovement(Entity<SWDashAbilityComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.IsDashing)
        {
            args.ModifySpeed(ent.Comp.SpeedWalkModifier, ent.Comp.SpeedSprintModifier);
        }
    }

    private void OnAfterAutoHandleState(Entity<SWDashAbilityComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        _movementSpeedModifierSystem.RefreshMovementSpeedModifiers(ent.Owner);
    }

    private void OnTryDash(Entity<SWDashAbilityComponent> ent, ref DashRequestedEvent args)
    {
        if (args.Handled || !_net.IsServer)
        {
            return;
        }

        StartDash(ent);
        args.Handled = true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_net.IsServer)
            return;

        var query = EntityQueryEnumerator<SWDashAbilityComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.IsDashing && _gameTiming.CurTime >= comp.DashEndTime)
            {
                StopDashing((uid, comp));
            }
        }
    }

    private void StopDashing(Entity<SWDashAbilityComponent> ent)
    {
        ent.Comp.IsDashing = false;
        Dirty(ent);
        _movementSpeedModifierSystem.RefreshMovementSpeedModifiers(ent.Owner);
    }

    private void StartDash(Entity<SWDashAbilityComponent> ent)
    {
        ent.Comp.IsDashing = true;
        ent.Comp.DashEndTime = _gameTiming.CurTime + TimeSpan.FromSeconds(ent.Comp.DashDuration);
        Dirty(ent);
        _movementSpeedModifierSystem.RefreshMovementSpeedModifiers(ent.Owner);
    }

    private void OnCompInit(Entity<SWDashAbilityComponent> ent, ref ComponentInit args)
    {
        _actions.AddAction(ent.Owner, ent.Comp.Action);
    }
}

public sealed partial class DashRequestedEvent : InstantActionEvent
{
}

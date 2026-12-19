using Content.Shared.ActionBlocker;
using Content.Shared.Interaction.Events;
using Content.Shared.Movement.Events;
using Content.Shared.Throwing;
using Robust.Shared.GameStates;

namespace Content.Shared._SW.ForceAbilities;

[RegisterComponent, NetworkedComponent]
public sealed partial class SWForceFearedComponent : Component
{
    public TimeSpan ExpiresAt;
}

[RegisterComponent, NetworkedComponent]
public sealed partial class SWForceMuffledComponent : Component
{
    public TimeSpan ExpiresAt;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SWForceChannelingComponent : Component
{
    [AutoNetworkedField]
    public bool Immobilize;
}

public sealed partial class SWForceDarkStatusSystem : EntitySystem
{
    [Dependency] private readonly ActionBlockerSystem _blocker = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<SWForceFearedComponent, SWForceGunSpreadEvent>(OnFearSpread);
        SubscribeLocalEvent<SWForceChannelingComponent, ComponentStartup>(OnChannelStarted);
        SubscribeLocalEvent<SWForceChannelingComponent, ComponentShutdown>(OnChannelStopped);
        SubscribeLocalEvent<SWForceChannelingComponent, UpdateCanMoveEvent>(OnChannelMove);
        SubscribeLocalEvent<SWForceChannelingComponent, AttackAttemptEvent>(OnChannelAttack);
        SubscribeLocalEvent<SWForceChannelingComponent, ThrowAttemptEvent>(OnChannelThrow);
        SubscribeLocalEvent<SWForceChannelingComponent, UseAttemptEvent>(OnChannelUse);
        SubscribeLocalEvent<SWForceChannelingComponent, InteractionAttemptEvent>(OnChannelInteract);
    }

    private void OnFearSpread(Entity<SWForceFearedComponent> ent, ref SWForceGunSpreadEvent args)
    {
        args.Multiplier *= 1.5f;
    }

    private void OnChannelStarted(Entity<SWForceChannelingComponent> ent, ref ComponentStartup args)
    {
        _blocker.UpdateCanMove(ent);
    }

    private void OnChannelStopped(Entity<SWForceChannelingComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _blocker.UpdateCanMove(ent);
    }

    private void OnChannelMove(Entity<SWForceChannelingComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.Immobilize && ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    private void OnChannelAttack(EntityUid uid, SWForceChannelingComponent component, AttackAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnChannelThrow(Entity<SWForceChannelingComponent> ent, ref ThrowAttemptEvent args) => args.Cancel();
    private void OnChannelUse(Entity<SWForceChannelingComponent> ent, ref UseAttemptEvent args) => args.Cancel();

    private void OnChannelInteract(Entity<SWForceChannelingComponent> ent, ref InteractionAttemptEvent args)
    {
        args.Cancelled = true;
    }
}

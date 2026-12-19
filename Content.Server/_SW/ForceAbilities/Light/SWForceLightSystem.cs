using Content.Shared._SW.ForceAbilities;
using Content.Shared._SW.TaskSystem;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server._SW.ForceAbilities;

public sealed partial class SWForceLightSystem : EntitySystem
{
    [Dependency] private readonly ActionBlockerSystem _blocker = default!;
    [Dependency] private readonly SharedActionsSystem _actions = default!;
    [Dependency] private readonly SharedContainerSystem _containers = default!;
    [Dependency] private readonly SharedDoAfterSystem _doAfter = default!;
    [Dependency] private readonly SWForceEffectsSystem _fx = default!;
    [Dependency] private readonly SharedInteractionSystem _interaction = default!;
    [Dependency] private readonly MobStateSystem _mob = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();

        // SharedActionsSystem broadcasts even when a purchased action has no companion component on its performer.
        SubscribeLocalEvent<SWForceStunDroidEvent>(OnStunDroid);
        SubscribeLocalEvent<SWForceProjectEvent>(OnProject);
        SubscribeLocalEvent<SWForceRescueEvent>(OnRescue);
        SubscribeLocalEvent<SWForceAcceptRescueEvent>(OnAcceptRescue);
        SubscribeLocalEvent<SWForceArmorEvent>(OnArmor);
        SubscribeLocalEvent<SWForceStasisEvent>(OnStasis);
        SubscribeLocalEvent<SWForceMeditationEvent>(OnMeditation);

        InitializeControl();
        InitializeProject();
        InitializeRescue();
        InitializeSupport();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdateControl();
        UpdateProject();
        UpdateRescue(frameTime);
        UpdateSupport();
    }

    private bool CanCast(EntityUid user)
    {
        return !TerminatingOrDeleted(user) && _mob.IsAlive(user) && !_containers.IsEntityInContainer(user) &&
            _blocker.CanInteract(user, null) && !HasComp<SWForceMeditatingComponent>(user);
    }

    private bool IsValidTarget(EntityUid target)
    {
        return !TerminatingOrDeleted(target) && !_containers.IsEntityInContainer(target);
    }

    private bool SameFaction(EntityUid source, EntityUid target)
    {
        return TryComp<SWFactionMemberComponent>(source, out var faction) &&
            !string.IsNullOrEmpty(faction.Faction) &&
            TryComp<SWFactionMemberComponent>(target, out var targetFaction) &&
            faction.Faction == targetFaction.Faction;
    }

}

using Content.Server._SW.Targeting;
using Content.Server._SW.TurretConsole;
using Content.Shared._SW;
using Content.Shared._SW.TaskSystem;
using Content.Shared.ActionBlocker;
using Content.Shared.DeviceLinking.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.SpireTurrets;

[RegisterComponent]
public sealed partial class SWSpireTurretComponent : Component
{
    [DataField(required: true)]
    public EntProtoId EnemyFaction;

    [DataField]
    public bool SettingsInitialized;
}

public sealed partial class SWSpireTurretSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IComponentFactory _componentFactory = default!;
    [Dependency] private SWTargetingConfigTargetsSystem _targeting = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private SharedMapSystem _map = default!;

    private static readonly ProtoId<ToolQualityPrototype> Pulsing = "Pulsing";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWSpireTurretComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<SWSpireTurretComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<SWSpireTurretComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<SWSpireTurretComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<SWSpireTurretComponent, SWTargetingProviderAvailableEvent>(OnProviderAvailable);
    }

    private void OnInit(Entity<SWSpireTurretComponent> ent, ref ComponentInit args)
    {
        if (ent.Comp.SettingsInitialized || !TryComp<SWTurretConsoleComponent>(ent, out var console))
            return;

        // Only the opposite faction is hostile. Unknown jobs, animals and people without ID stay safe.
        foreach (var job in console.Jobs)
            console.JobsAllowed[job] = true;

        if (_prototypes.TryIndex<EntityPrototype>(ent.Comp.EnemyFaction, out var proto) &&
            proto.TryGetComponent<SWFactionComponent>(out var faction, _componentFactory))
        {
            foreach (var job in faction.RelatedJobs)
            {
                var id = job.Id;
                if (!console.Jobs.Contains(id))
                    console.Jobs.Add(id);
                console.JobsAllowed[id] = false;
            }
        }

        ent.Comp.SettingsInitialized = true;
    }

    private void OnStartup(Entity<SWSpireTurretComponent> ent, ref ComponentStartup args)
    {
        // Initialized map saves do not receive MapInit again, so restore the runtime-only target link.
        if (_map.IsInitialized(Transform(ent).MapUid))
            _targeting.RegisterTarget(ent, ent);
    }

    private void OnMapInit(Entity<SWSpireTurretComponent> ent, ref MapInitEvent args)
    {
        // The deployed unit has no external targeting links, including links to nearby consoles.
        RemComp<DeviceLinkSourceComponent>(ent);
        _targeting.RegisterTarget(ent, ent);
    }

    private bool CanConfigure(EntityUid turret, EntityUid user)
    {
        return !TerminatingOrDeleted(turret) &&
               _blocker.CanInteract(user, turret) &&
               _interaction.IsAccessible(user, turret) &&
               _interaction.InRangeUnobstructed(user, turret) &&
               _hands.GetActiveItem(user) is { } tool && _tools.HasQuality(tool, Pulsing);
    }

    private void OnInteractUsing(Entity<SWSpireTurretComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || _hands.GetActiveItem(args.User) != args.Used ||
            !_tools.HasQuality(args.Used, Pulsing) || !CanConfigure(ent, args.User))
            return;

        args.Handled = true;
        _ui.TryOpenUi(ent.Owner, SWTurretConsoleUiKey.Key, args.User);
    }

    private void OnProviderAvailable(Entity<SWSpireTurretComponent> ent, ref SWTargetingProviderAvailableEvent args)
    {
        // A null user is an internal config refresh; BUI changes must pass all checks again.
        if (args.User is not { } user)
            return;

        if (!CanConfigure(ent, user) || !_ui.IsUiOpen(ent.Owner, SWTurretConsoleUiKey.Key, user))
            args.Cancel();
    }
}

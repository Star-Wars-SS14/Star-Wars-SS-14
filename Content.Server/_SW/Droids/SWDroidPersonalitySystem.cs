using Content.Server._SW.GlobalWar;
using Content.Server._SW.GlobalWar.Identity;
using Content.Shared._SW.GlobalWar;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared._SW.Droids;
using Content.Shared.Access.Systems;
using Content.Shared.Containers;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Power;
using Content.Shared.PowerCell;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.Droids;

[RegisterComponent]
public sealed partial class SWDroidPersonalityHostComponent : Component
{
    [DataField] public bool Enabled = true;
    [DataField] public float MinimumCharge = 0.6f;
    [DataField(required: true)] public ComponentRegistry RoleComponents = new();
    [DataField(required: true)] public Dictionary<string, string> RoleDescriptions = new();

    public string? PublishedDescription;
    public string? PublishedFaction;
    public bool HadPower;
}

public sealed partial class SWDroidPersonalitySystem : EntitySystem
{
    [Dependency] private SWGlobalWarGameruleSystem _war = default!;
    [Dependency] private SWGlobalWarIdentitySystem _identity = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PowerCellSystem _power = default!;
    [Dependency] private SharedBorgSystem _borg = default!;
    [Dependency] private SharedAccessSystem _access = default!;
    [Dependency] private NPCSystem _npc = default!;

    private float _powerCheckDelay;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWDroidPersonalityHostComponent, MapInitEvent>(OnMapInit, after: [typeof(ContainerFillSystem)]);
        SubscribeLocalEvent<SWDroidPersonalityHostComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<SWDroidPersonalityHostComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<SWDroidPersonalityHostComponent, ContainerIsRemovingAttemptEvent>(OnRemoveAttempt);
        SubscribeLocalEvent<SWDroidPersonalityHostComponent, MindRemovedMessage>(OnMindRemoved, after: [typeof(GhostRoleSystem)]);
        SubscribeLocalEvent<SWDroidPersonalityHostComponent, MobStateChangedEvent>(OnMobState, after: [typeof(GhostRoleSystem)]);
        SubscribeLocalEvent<SWDroidPersonalityHostComponent, PowerCellChangedEvent>(OnCellChanged);
        SubscribeLocalEvent<SWDroidPersonalityHostComponent, BatteryStateChangedEvent>(OnBatteryStateChanged);
        SubscribeLocalEvent<SWDroidPersonalityHostComponent, ChargeChangedEvent>(OnChargeChanged);
        SubscribeLocalEvent<SWDroidPersonalityHostComponent, TakeGhostRoleEvent>(OnTakeRole, before: [typeof(GhostRoleSystem)]);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        // Continuous battery drain and recharge only report empty/full, not the borg's activation threshold.
        _powerCheckDelay -= frameTime;
        if (_powerCheckDelay > 0f)
            return;

        _powerCheckDelay = 0.5f;
        var query = EntityQueryEnumerator<SWDroidPersonalityHostComponent>();
        while (query.MoveNext(out var uid, out var host))
        {
            if (host.Enabled && host.HadPower != HasPower(uid, host))
                Refresh((uid, host));
        }
    }

    private void OnMapInit(Entity<SWDroidPersonalityHostComponent> ent, ref MapInitEvent args) => Refresh(ent);
    private void OnCellChanged(Entity<SWDroidPersonalityHostComponent> ent, ref PowerCellChangedEvent args) => Refresh(ent);
    private void OnBatteryStateChanged(Entity<SWDroidPersonalityHostComponent> ent, ref BatteryStateChangedEvent args) => Refresh(ent);
    private void OnChargeChanged(Entity<SWDroidPersonalityHostComponent> ent, ref ChargeChangedEvent args) => Refresh(ent);
    private void OnMobState(Entity<SWDroidPersonalityHostComponent> ent, ref MobStateChangedEvent args) => Refresh(ent);
    private void OnMindRemoved(Entity<SWDroidPersonalityHostComponent> ent, ref MindRemovedMessage args) => Refresh(ent);

    private void OnInserted(Entity<SWDroidPersonalityHostComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (HasComp<SWDroidModuleCategoryComponent>(args.Entity))
            Refresh(ent);
    }

    private void OnRemoved(Entity<SWDroidPersonalityHostComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (TryComp<BorgChassisComponent>(ent, out var chassis) && args.Container == chassis.ModuleContainer)
            Refresh(ent);
    }

    private void OnRemoveAttempt(Entity<SWDroidPersonalityHostComponent> ent, ref ContainerIsRemovingAttemptEvent args)
    {
        if (TryComp<BorgChassisComponent>(ent, out var chassis) && args.Container == chassis.ModuleContainer &&
            TryComp<MindContainerComponent>(ent, out var mind) && mind.HasMind && _mobState.IsAlive(ent) &&
            (HasComp<SWDroidPersonalityModuleComponent>(args.EntityUid) || HasComp<SWDroidFactionModuleComponent>(args.EntityUid)))
            args.Cancel();
    }

    private void OnTakeRole(Entity<SWDroidPersonalityHostComponent> ent, ref TakeGhostRoleEvent args)
    {
        // Recheck hardware and the actual installed chip before the mind transfer.
        Refresh(ent);
        if (!ent.Comp.Enabled || ent.Comp.PublishedDescription == null || !HasPower(ent.Owner, ent.Comp))
        {
            args.Cancelled = true;
            return;
        }

        if (!_war.TryGetGlobalWarGamerule(out _))
            return;

        var faction = ent.Comp.PublishedFaction switch
        {
            "RepublicFaction" => SWGlobalWarFaction.Republic,
            "EmpireFaction" => SWGlobalWarFaction.Empire,
            _ => SWGlobalWarFaction.Neutral,
        };

        if (!_identity.CanJoin(args.Player.UserId, faction))
            args.Cancelled = true;
    }

    private bool HasPower(EntityUid uid, SWDroidPersonalityHostComponent host) =>
        _power.HasCharge(uid, host.MinimumCharge) && _power.HasDrawCharge(uid);

    private void Refresh(Entity<SWDroidPersonalityHostComponent> ent)
    {
        if (!ent.Comp.Enabled || TerminatingOrDeleted(ent) ||
            !TryComp<BorgChassisComponent>(ent, out var chassis) || chassis.ModuleContainer == null)
            return;

        ent.Comp.HadPower = HasPower(ent.Owner, ent.Comp);
        if (!_mobState.IsAlive(ent) || !ent.Comp.HadPower)
        {
            Withdraw(ent);
            return;
        }

        if (TryComp<MindContainerComponent>(ent, out var mind) && mind.HasMind)
            return;

        // Container messages can arrive before the chip has updated the chassis' faction.
        string? faction = null;
        var personality = false;
        foreach (var module in chassis.ModuleContainer.ContainedEntities)
        {
            if (HasComp<SWDroidAICoreModuleComponent>(module))
            {
                Withdraw(ent);
                // A borg switches off when its mind leaves. An AI core has no mind to reactivate it.
                if (!chassis.Active)
                {
                    _borg.SetActive((ent.Owner, chassis), true);
                    _access.SetAccessEnabled(ent, true);
                    if (TryComp<HTNComponent>(ent, out var htn))
                        _npc.WakeNPC(ent, htn);
                }
                return;
            }

            personality |= HasComp<SWDroidPersonalityModuleComponent>(module);
            if (TryComp<SWDroidFactionModuleComponent>(module, out var chip))
                faction = chip.Faction;
        }

        if (!personality || faction == null || !ent.Comp.RoleDescriptions.TryGetValue(faction, out var description))
        {
            Withdraw(ent);
            return;
        }

        // GhostRoleSystem owns registration, takeover and re-registration when the mind leaves.
        if (ent.Comp.PublishedDescription == description)
        {
            ent.Comp.PublishedFaction = faction;
            return;
        }

        Withdraw(ent);
        if (HasComp<GhostRoleComponent>(ent) || HasComp<GhostTakeoverAvailableComponent>(ent))
            return;

        EntityManager.AddComponents(ent, ent.Comp.RoleComponents);
        Comp<GhostRoleComponent>(ent).RoleDescription = description;
        ent.Comp.PublishedDescription = description;
        ent.Comp.PublishedFaction = faction;
    }

    private void Withdraw(Entity<SWDroidPersonalityHostComponent> ent)
    {
        if (ent.Comp.PublishedDescription == null)
            return;

        ent.Comp.PublishedDescription = null;
        ent.Comp.PublishedFaction = null;
        RemComp<GhostTakeoverAvailableComponent>(ent);
        RemComp<GhostRoleComponent>(ent);
    }
}

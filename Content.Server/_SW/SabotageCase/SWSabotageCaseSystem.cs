using System.Linq;
using Content.Shared._SW.SabotageCase;
using Content.Shared.ActionBlocker;
using Content.Shared.Construction.Components;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Storage;
using Content.Shared.Tools.Systems;
using Content.Shared.Trigger;
using Content.Shared.Trigger.Components;
using Content.Shared.Trigger.Systems;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Map.Components;

namespace Content.Server._SW.SabotageCase;

public sealed partial class SWSabotageCaseSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private TriggerSystem _trigger = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWSabotageCaseInstallerComponent, ComponentShutdown>(OnInstallerShutdown);
        SubscribeLocalEvent<DoAfterComponent, ComponentShutdown>(OnDoAfterShutdown);
        SubscribeLocalEvent<SWSabotageCaseComponent, ComponentShutdown>(OnCaseShutdown);
        SubscribeLocalEvent<SWSabotageCaseComponent, ContainerIsInsertingAttemptEvent>(OnInsert);
        SubscribeLocalEvent<SWSabotageCaseComponent, ContainerIsRemovingAttemptEvent>(OnRemove);
        SubscribeLocalEvent<SWSabotageCaseComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<SWSabotageCaseComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<SWSabotageCaseComponent, ContainerGettingInsertedAttemptEvent>(OnGettingInserted);
        SubscribeLocalEvent<SWSabotageCaseComponent, PickupAttemptEvent>(OnPickup);
        SubscribeLocalEvent<SWSabotageCaseComponent, UnanchorAttemptEvent>(OnUnanchor);
        SubscribeLocalEvent<SWSabotageCaseComponent, AnchorStateChangedEvent>(OnAnchorChanged);
        SubscribeLocalEvent<SWSabotageCaseComponent, GetVerbsEvent<AlternativeVerb>>(OnVerbs);
        SubscribeLocalEvent<SWSabotageCaseComponent, StorageInteractAttemptEvent>(OnStorageInteractAttempt);
        SubscribeLocalEvent<SWSabotageCaseComponent, BoundUserInterfaceMessageAttempt>(OnUiAttempt);
        SubscribeLocalEvent<SWSabotageCaseComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<SWSabotageCaseComponent, AttemptTriggerEvent>(OnAttemptTrigger);
        SubscribeLocalEvent<SWSabotageCaseComponent, TriggerEvent>(OnTrigger);
        SubscribeLocalEvent<SWSabotageCaseComponent, DoAfterAttemptEvent<SWSabotageCaseInstallDoAfterEvent>>(OnInstallAttempt);
        SubscribeLocalEvent<SWSabotageCaseComponent, SWSabotageCaseInstallDoAfterEvent>(OnInstallFinished);
        SubscribeLocalEvent<SWSabotageCaseComponent, DoAfterAttemptEvent<SWSabotageCaseDisarmDoAfterEvent>>(OnDisarmAttempt);
        SubscribeLocalEvent<SWSabotageCaseComponent, SWSabotageCaseDisarmDoAfterEvent>(OnDisarmFinished);
        SubscribeLocalEvent<SWSabotagePayloadComponent, AttemptTriggerEvent>(OnPayloadTrigger);
        SubscribeLocalEvent<SWSabotagePayloadComponent, ActiveTimerTriggerEvent>(OnPayloadTimer);
    }

    private void OnInsert(Entity<SWSabotageCaseComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (args.Container.ID != StorageComponent.ContainerId)
            return;
        if (ent.Comp.Installed || ent.Comp.Installing || HasComp<ActiveTimerTriggerComponent>(args.EntityUid))
        {
            args.Cancel();
            return;
        }
        var prototype = MetaData(args.EntityUid).EntityPrototype?.ID;
        if (prototype == null || (!ent.Comp.Combat.Contains(prototype) && !ent.Comp.Charges.Contains(prototype) && !ent.Comp.Support.Contains(prototype)))
        {
            args.Cancel();
            return;
        }
        var contents = args.Container.ContainedEntities;
        var combat = 0;
        var charges = 0;
        foreach (var item in contents)
        {
            var id = MetaData(item).EntityPrototype?.ID;
            if (id == null)
            {
                args.Cancel();
                return;
            }
            if (ent.Comp.Combat.Contains(id))
                combat++;
            if (ent.Comp.Charges.Contains(id))
                charges++;
        }
        if (contents.Count >= ent.Comp.MaxItems ||
            (ent.Comp.Combat.Contains(prototype) && (charges > 0 || combat >= ent.Comp.MaxCombat)) ||
            (ent.Comp.Charges.Contains(prototype) && (charges > 0 || combat > 0)))
            args.Cancel();
    }

    private void OnRemove(Entity<SWSabotageCaseComponent> ent, ref ContainerIsRemovingAttemptEvent args)
    {
        if (args.Container.ID == StorageComponent.ContainerId && !ent.Comp.Releasing && (ent.Comp.Installing || ent.Comp.Installed))
            args.Cancel();
    }

    private void OnInserted(Entity<SWSabotageCaseComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID == StorageComponent.ContainerId)
            EnsureComp<SWSabotagePayloadComponent>(args.Entity);
    }

    private void OnRemoved(Entity<SWSabotageCaseComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == StorageComponent.ContainerId)
            RemComp<SWSabotagePayloadComponent>(args.Entity);
    }

    private void OnPayloadTrigger(Entity<SWSabotagePayloadComponent> ent, ref AttemptTriggerEvent args) => args.Cancelled = true;

    private void OnPayloadTimer(Entity<SWSabotagePayloadComponent> ent, ref ActiveTimerTriggerEvent args) => _trigger.StopTimerTrigger(ent.Owner);

    private void OnGettingInserted(Entity<SWSabotageCaseComponent> ent, ref ContainerGettingInsertedAttemptEvent args)
    {
        if (ent.Comp.Installing || ent.Comp.Installed)
            args.Cancel();
    }

    private void OnPickup(Entity<SWSabotageCaseComponent> ent, ref PickupAttemptEvent args)
    {
        if (ent.Comp.Installing || ent.Comp.Installed)
            args.Cancel();
    }

    private void OnUnanchor(Entity<SWSabotageCaseComponent> ent, ref UnanchorAttemptEvent args)
    {
        if (ent.Comp.Installed)
            args.Cancel();
    }

    private void OnAnchorChanged(Entity<SWSabotageCaseComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (args.Anchored || !ent.Comp.Installed)
            return;
        ent.Comp.Installed = false;
        _trigger.StopTimerTrigger(ent.Owner);
    }

    private bool OnFloor(EntityUid uid)
    {
        var xform = Transform(uid);
        return xform.GridUid is { } grid && xform.ParentUid == grid && !_containers.IsEntityInContainer(uid) &&
               TryComp<MapGridComponent>(grid, out var mapGrid) &&
               _map.TryGetTileRef(grid, mapGrid, xform.Coordinates, out var tile) && !tile.Tile.IsEmpty;
    }
    private bool HasContents(EntityUid uid) => TryComp<StorageComponent>(uid, out var storage) && storage.Container.ContainedEntities.Count > 0;
    private bool ValidUser(EntityUid uid, EntityUid user) => !TerminatingOrDeleted(uid) && !TerminatingOrDeleted(user) &&
        _blocker.CanInteract(user, uid) && _interaction.IsAccessible(user, uid) && _interaction.InRangeUnobstructed(user, uid);
    private bool ValidInstall(Entity<SWSabotageCaseComponent> ent, EntityUid user) =>
        !ent.Comp.Installed && !Transform(ent).Anchored && OnFloor(ent) && HasContents(ent) && ValidUser(ent, user);
    private bool ValidDisarm(Entity<SWSabotageCaseComponent> ent, EntityUid user, EntityUid? tool) =>
        ent.Comp.Installed && Transform(ent).Anchored && OnFloor(ent) && ValidUser(ent, user) && tool != null &&
        _hands.GetActiveItem(user) == tool && _tools.HasQuality(tool.Value, ent.Comp.DisarmQuality);

    private void OnStorageInteractAttempt(Entity<SWSabotageCaseComponent> ent, ref StorageInteractAttemptEvent args)
    {
        if (ent.Comp.Installing || ent.Comp.Installed)
            args.Cancelled = true;
    }

    private void OnUiAttempt(Entity<SWSabotageCaseComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.UiKey is StorageComponent.StorageUiKey.Key && (ent.Comp.Installing || ent.Comp.Installed))
            args.Cancel();
    }
    private void OnVerbs(Entity<SWSabotageCaseComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null)
            return;
        var user = args.User;
        if (!ent.Comp.Installing && ValidInstall(ent, user))
            args.Verbs.Add(new AlternativeVerb { Text = Loc.GetString("sw-sabotage-case-install"), Act = () => StartInstall(ent, user) });
        var tool = _hands.GetActiveItem(user);
        if (ValidDisarm(ent, user, tool))
            args.Verbs.Add(new AlternativeVerb { Text = Loc.GetString("sw-sabotage-case-disarm"), Act = () => StartDisarm(ent, user, tool!.Value) });
    }

    private void StartInstall(Entity<SWSabotageCaseComponent> ent, EntityUid user)
    {
        if (ent.Comp.Installing || !ValidInstall(ent, user))
            return;
        ent.Comp.Installing = true;
        ent.Comp.Installer = user;
        var generation = ++ent.Comp.InstallGeneration;
        EnsureComp<SWSabotageCaseInstallerComponent>(user).Cases[ent.Owner] = generation;
        _ui.CloseUi(ent.Owner, StorageComponent.StorageUiKey.Key);
        var after = new DoAfterArgs(EntityManager, user, ent.Comp.InstallDelay, new SWSabotageCaseInstallDoAfterEvent { Generation = generation }, ent, ent)
        { BreakOnMove = true, BreakOnDamage = true, NeedHand = true, AttemptFrequency = AttemptFrequency.EveryTick };
        if (!_doAfter.TryStartDoAfter(after))
            ClearInstall(ent, user, generation);
    }

    private void OnInstallAttempt(Entity<SWSabotageCaseComponent> ent, ref DoAfterAttemptEvent<SWSabotageCaseInstallDoAfterEvent> args)
    {
        if (!IsCurrentInstall(ent, args.Event.User, args.Event.Generation) || !ValidInstall(ent, args.Event.User))
            args.Cancel();
    }

    private void OnInstallFinished(Entity<SWSabotageCaseComponent> ent, ref SWSabotageCaseInstallDoAfterEvent args)
    {
        if (!IsCurrentInstall(ent, args.User, args.Generation))
            return;
        var valid = !args.Cancelled && ValidInstall(ent, args.User);
        ClearInstall(ent, args.User, args.Generation);
        if (valid && _transform.AnchorEntity(ent.Owner, Transform(ent)))
            ent.Comp.Installed = true;
    }

    private bool IsCurrentInstall(Entity<SWSabotageCaseComponent> ent, EntityUid user, int generation) =>
        ent.Comp.Installing && ent.Comp.Installer == user && ent.Comp.InstallGeneration == generation;

    private void ClearInstall(Entity<SWSabotageCaseComponent> ent, EntityUid user, int generation)
    {
        if (!IsCurrentInstall(ent, user, generation))
            return;
        ent.Comp.Installing = false;
        ent.Comp.Installer = null;
        if (TryComp<SWSabotageCaseInstallerComponent>(user, out var installer) &&
            installer.Cases.TryGetValue(ent.Owner, out var tracked) && tracked == generation)
            installer.Cases.Remove(ent.Owner);
    }

    private void ClearInstaller(EntityUid user, SWSabotageCaseInstallerComponent installer)
    {
        foreach (var (uid, generation) in installer.Cases.ToArray())
        {
            if (TryComp<SWSabotageCaseComponent>(uid, out var caseComp))
                ClearInstall((uid, caseComp), user, generation);
        }
        installer.Cases.Clear();
    }

    private void OnInstallerShutdown(Entity<SWSabotageCaseInstallerComponent> ent, ref ComponentShutdown args) =>
        ClearInstaller(ent.Owner, ent.Comp);

    private void OnDoAfterShutdown(Entity<DoAfterComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<SWSabotageCaseInstallerComponent>(ent, out var installer))
            ClearInstaller(ent.Owner, installer);
    }

    private void OnCaseShutdown(Entity<SWSabotageCaseComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Installer is { } user)
            ClearInstall(ent, user, ent.Comp.InstallGeneration);
    }

    private void StartDisarm(Entity<SWSabotageCaseComponent> ent, EntityUid user, EntityUid tool)
    {
        if (!ValidDisarm(ent, user, tool))
            return;
        var after = new DoAfterArgs(EntityManager, user, ent.Comp.DisarmDelay, new SWSabotageCaseDisarmDoAfterEvent(), ent, ent, tool)
        { BreakOnMove = true, BreakOnDamage = true, NeedHand = true, AttemptFrequency = AttemptFrequency.EveryTick };
        _doAfter.TryStartDoAfter(after);
    }

    private void OnDisarmAttempt(Entity<SWSabotageCaseComponent> ent, ref DoAfterAttemptEvent<SWSabotageCaseDisarmDoAfterEvent> args)
    {
        if (!ValidDisarm(ent, args.Event.User, args.Event.Used))
            args.Cancel();
    }

    private void OnDisarmFinished(Entity<SWSabotageCaseComponent> ent, ref SWSabotageCaseDisarmDoAfterEvent args)
    {
        if (args.Cancelled || !ValidDisarm(ent, args.User, args.Used))
            return;
        _trigger.StopTimerTrigger(ent.Owner);
        ent.Comp.Installed = false;
        _transform.Unanchor(ent.Owner, Transform(ent));
    }

    private void OnAttemptTrigger(Entity<SWSabotageCaseComponent> ent, ref AttemptTriggerEvent args)
    {
        if (args.Key != "signal" && args.Key != "timer")
        {
            args.Cancelled = true;
            return;
        }

        var timerActive = HasComp<ActiveTimerTriggerComponent>(ent);
        args.Cancelled |= !ent.Comp.Installed || !Transform(ent).Anchored || !OnFloor(ent) || !HasContents(ent) ||
                          (args.Key == "signal" ? timerActive : !timerActive);
    }

    private void OnTrigger(Entity<SWSabotageCaseComponent> ent, ref TriggerEvent args)
    {
        if (args.Key != "timer" || !ent.Comp.Installed || !TryComp<StorageComponent>(ent, out var storage))
            return;
        ent.Comp.Releasing = true;
        var contents = storage.Container.ContainedEntities.ToArray();
        foreach (var item in contents)
            _containers.Remove(item, storage.Container, force: true);
        foreach (var item in contents)
        {
            if (TerminatingOrDeleted(item))
                continue;
            _trigger.Trigger(item, args.User, "timer", false);
            QueueDel(item);
        }
        args.Handled = true;
        QueueDel(ent);
    }

    private void OnExamined(Entity<SWSabotageCaseComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;
        args.PushMarkup(Loc.GetString(ent.Comp.Installed ? "sw-sabotage-case-examine-installed" : "sw-sabotage-case-examine-free"));
    }
}

using System.Linq;
using Content.Server._SW.TaskSystem.TaskItemsContainer;
using Content.Server.GameTicking;
using Content.Server.Destructible;
using Content.Shared._SW.TaskSystem;
using Content.Shared.Destructible;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Random;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.TaskSystem.RelicHunt;

public sealed partial class SWRelicHuntSystem : EntitySystem
{
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private SWFactionGameruleSystem _factions = default!;
    [Dependency] private SWTasksGameRuleSystem _tasks = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    private bool _checkingCounter;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWRelicHuntComponent, SWTaskCheckRequirementsEvent>(OnCheck);
        SubscribeLocalEvent<SWRelicHuntComponent, SWTaskInitEvent>(OnInit);
        SubscribeLocalEvent<SWRelicHuntComponent, SWGetProgressEvent>(OnProgress);
        SubscribeLocalEvent<SWRelicHuntComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<SWRelicHuntBoxComponent, DestructionEventArgs>(OnBoxDestroyed);
    }

    private List<EntityUid> FindBoxes(SWRelicHuntSettings settings)
    {
        var result = new List<EntityUid>();
        var q = EntityQueryEnumerator<MetaDataComponent, TransformComponent, DestructibleComponent>();
        while (q.MoveNext(out var uid, out var meta, out var xform, out _))
        {
            if (meta.EntityPrototype?.ID == settings.Box.Id && xform.MapID == _ticker.DefaultMap &&
                xform.GridUid != null && xform.ParentUid == xform.GridUid &&
                !_containers.IsEntityInContainer(uid) && !HasComp<SWRelicHuntBoxComponent>(uid))
                result.Add(uid);
        }
        return result;
    }

    private bool HasSafe(string faction)
    {
        var q = EntityQueryEnumerator<SWTaskItemsContainerComponent, TransformComponent>();
        while (q.MoveNext(out _, out var safe, out var xform))
            if (safe.Faction == faction && xform.MapID == _ticker.DefaultMap)
                return true;
        return false;
    }

    private bool Ready(EntityUid taskUid, SWRelicHuntSettings settings, string owner, out List<EntityUid> boxes)
    {
        boxes = new();
        if (_ticker.DefaultMap == MapId.Nullspace || settings.CoordinateStep <= 0 ||
            settings.Counters.Count == 0 || settings.Counters.ContainsKey(owner) ||
            string.IsNullOrWhiteSpace(settings.Hint) || string.IsNullOrWhiteSpace(settings.DiscoveredHint) ||
            _factions.GetFactionEntity(owner) is not { } ownFaction ||
            !TryComp<SWTaskContainerComponent>(ownFaction.Owner, out var ownTasks) || !HasSafe(owner))
            return false;
        var ownAdded = ownTasks.CurrentTasks.Exists(t => t.Owner == taskUid);
        if (ownTasks.CurrentTasks.Count - (ownAdded ? 1 : 0) >= ownTasks.MaxAmountOfTasks)
            return false;
        boxes = FindBoxes(settings);
        if (boxes.Count == 0)
            return false;
        foreach (var (faction, proto) in settings.Counters)
        {
            if (_factions.GetFactionEntity(faction) is not { } entity ||
                !TryComp<SWTaskContainerComponent>(entity.Owner, out var tasks) ||
                tasks.CurrentTasks.Count >= tasks.MaxAmountOfTasks || !HasSafe(faction))
                return false;
            if (!_prototypes.TryIndex<EntityPrototype>(proto.Id, out var prototype) || prototype.Abstract)
                return false;
            if (!prototype.TryGetComponent<SWTaskComponent>(out _, EntityManager.ComponentFactory) ||
                !prototype.TryGetComponent<SWRelicHuntComponent>(out var counter, EntityManager.ComponentFactory) ||
                counter.Settings != null)
                return false;
            _checkingCounter = true;
            try
            {
                if (!_tasks.CheckTask(proto.Id, faction))
                    return false;
            }
            finally
            {
                _checkingCounter = false;
            }
        }
        return true;
    }

    private void OnCheck(Entity<SWRelicHuntComponent> ent, ref SWTaskCheckRequirementsEvent args)
    {
        if (ent.Comp.Settings is { } settings &&
            (_checkingCounter || !Ready(ent.Owner, settings, Comp<SWTaskComponent>(ent).OwningFaction, out _)))
            args.Cancel();
    }

    private void OnInit(Entity<SWRelicHuntComponent> ent, ref SWTaskInitEvent args)
    {
        if (ent.Comp.MissionInitialized || ent.Comp.Settings is not { } settings)
            return;
        var task = Comp<SWTaskComponent>(ent);
        if (!Ready(ent.Owner, settings, task.OwningFaction, out var boxes))
            return;
        ent.Comp.MissionInitialized = true;
        var box = _random.Pick(boxes);
        ent.Comp.BoxEntity = box;
        EnsureComp<SWRelicHuntBoxComponent>(box).Task = ent.Owner;
        var pos = _transform.GetWorldPosition(box);
        var step = settings.CoordinateStep;
        task.Description = Loc.GetString(settings.Hint,
            ("x", (int) Math.Round(pos.X / step) * step), ("y", (int) Math.Round(pos.Y / step) * step));
        foreach (var (faction, proto) in settings.Counters)
        {
            var counterpart = _tasks.AddTaskNoInit(faction, proto.Id);
            Comp<SWRelicHuntComponent>(counterpart).Source = ent.Owner;
            _tasks.InitTask(counterpart);
        }
    }

    private void OnBoxDestroyed(Entity<SWRelicHuntBoxComponent> ent, ref DestructionEventArgs args)
    {
        if (!TryComp<SWRelicHuntComponent>(ent.Comp.Task, out var hunt) ||
            hunt.BoxEntity != ent.Owner || hunt.RelicEntity != null || hunt.Settings is not { } settings)
            return;
        hunt.BoxEntity = null;
        hunt.RelicEntity = Spawn(settings.Relic, Transform(ent.Owner).Coordinates);
        RemComp<SWRelicHuntBoxComponent>(ent);
    }

    private void OnProgress(Entity<SWRelicHuntComponent> ent, ref SWGetProgressEvent args)
    {
        var hunt = ent.Comp;
        if (hunt.Source is { } source && !TryComp(source, out hunt))
        {
            args.Progress = 0;
            args.Handled = true;
            return;
        }
        if (!hunt.HintCleared && hunt.RelicEntity is { } held && !TerminatingOrDeleted(held) &&
            _containers.IsEntityInContainer(held))
        {
            hunt.HintCleared = true;
            var sourceUid = ent.Comp.Source ?? ent.Owner;
            if (TryComp<SWTaskComponent>(sourceUid, out var sourceTask))
                sourceTask.Description = Loc.GetString(hunt.Settings!.DiscoveredHint);
        }
        var faction = Comp<SWTaskComponent>(ent).OwningFaction;
        args.Progress = 0;
        if (hunt.RelicEntity is { } relic && !TerminatingOrDeleted(relic))
        {
            var q = EntityQueryEnumerator<SWTaskItemsContainerComponent, ContainerManagerComponent>();
            while (q.MoveNext(out var uid, out var safe, out var manager))
            {
                if (safe.Faction != faction || Transform(uid).MapID != _ticker.DefaultMap)
                    continue;
                foreach (var container in _containers.GetAllContainers(uid, manager))
                    if (container.ContainedEntities.Contains(relic))
                        args.Progress = 1;
            }
        }
        args.Handled = true;
    }

    private void OnShutdown(Entity<SWRelicHuntComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Source != null)
            return;
        if (ent.Comp.BoxEntity is { } box && !TerminatingOrDeleted(box))
            RemComp<SWRelicHuntBoxComponent>(box);
        if (ent.Comp.RelicEntity is { } relic && !TerminatingOrDeleted(relic))
            QueueDel(relic);
    }
}

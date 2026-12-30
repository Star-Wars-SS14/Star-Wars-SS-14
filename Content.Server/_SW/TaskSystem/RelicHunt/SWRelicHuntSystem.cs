using System.Linq;
using Content.Server._SW.TaskSystem.TaskItemsContainer;
using Content.Server.GameTicking;
using Content.Server.Destructible;
using Content.Shared._SW.TaskSystem;
using Content.Shared.Destructible;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server._SW.TaskSystem.RelicHunt;

public sealed class SWRelicHuntSystem : EntitySystem
{
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private SWFactionGameruleSystem _factions = default!;
    [Dependency] private SWTasksGameRuleSystem _tasks = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IRobustRandom _random = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWRelicHuntComponent, SWTaskCheckRequirementsEvent>(OnCheck);
        SubscribeLocalEvent<SWRelicHuntComponent, SWTaskInitEvent>(OnInit);
        SubscribeLocalEvent<SWRelicHuntComponent, SWGetProgressEvent>(OnProgress);
        SubscribeLocalEvent<SWRelicHuntComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<SWRelicHuntBoxComponent, DestructionEventArgs>(OnBoxDestroyed);
    }

    private List<EntityUid> FindBoxes(SWRelicHuntComponent comp)
    {
        var result = new List<EntityUid>();
        var q = EntityQueryEnumerator<MetaDataComponent, TransformComponent, DestructibleComponent>();
        while (q.MoveNext(out var uid, out var meta, out var xform, out _))
        {
            if (meta.EntityPrototype?.ID == comp.Box.Id && xform.MapID == _ticker.DefaultMap &&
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

    private bool Ready(SWRelicHuntComponent comp, string owner)
    {
        if (_ticker.DefaultMap == MapId.Nullspace || FindBoxes(comp).Count == 0 || !comp.Factions.Contains(owner))
            return false;
        foreach (var faction in comp.Factions)
        {
            if (_factions.GetFactionEntity(faction) is not { } entity ||
                !TryComp<SWTaskContainerComponent>(entity.Owner, out var tasks) ||
                !HasSafe(faction))
                return false;
            if (faction != owner && (!comp.Counters.TryGetValue(faction, out var task) ||
                tasks.CurrentTasks.Count >= tasks.MaxAmountOfTasks || !_tasks.CheckTask(task.Id, faction)))
                return false;
        }
        return true;
    }

    private void OnCheck(Entity<SWRelicHuntComponent> ent, ref SWTaskCheckRequirementsEvent args)
    {
        if (ent.Comp.Counters.Count != 0 && !Ready(ent.Comp, Comp<SWTaskComponent>(ent).OwningFaction))
            args.Cancel();
    }

    private void OnInit(Entity<SWRelicHuntComponent> ent, ref SWTaskInitEvent args)
    {
        if (ent.Comp.Initialized || ent.Comp.Counters.Count == 0)
            return;
        var task = Comp<SWTaskComponent>(ent);
        if (!Ready(ent.Comp, task.OwningFaction))
            return;
        ent.Comp.Initialized = true;
        var box = _random.Pick(FindBoxes(ent.Comp));
        ent.Comp.BoxEntity = box;
        EnsureComp<SWRelicHuntBoxComponent>(box).Task = ent.Owner;
        var pos = _transform.GetWorldPosition(box);
        task.Description = Loc.GetString("sw-relic-hunt-mandalorian-description",
            ("x", (int) Math.Round(pos.X / 25) * 25), ("y", (int) Math.Round(pos.Y / 25) * 25));
        foreach (var (faction, proto) in ent.Comp.Counters)
        {
            var counterpart = _tasks.AddTaskNoInit(faction, proto.Id);
            Comp<SWRelicHuntComponent>(counterpart).Source = ent.Owner;
            _tasks.InitTask(counterpart);
        }
    }

    private void OnBoxDestroyed(Entity<SWRelicHuntBoxComponent> ent, ref DestructionEventArgs args)
    {
        if (!TryComp<SWRelicHuntComponent>(ent.Comp.Task, out var hunt) ||
            hunt.BoxEntity != ent.Owner || hunt.RelicEntity != null)
            return;
        hunt.BoxEntity = null;
        hunt.RelicEntity = Spawn(hunt.Relic, Transform(ent.Owner).Coordinates);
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
                sourceTask.Description = Loc.GetString("sw-relic-hunt-after-discovery");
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

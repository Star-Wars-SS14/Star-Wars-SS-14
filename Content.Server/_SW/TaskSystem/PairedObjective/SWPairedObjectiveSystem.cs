using Content.Server._SW.TaskSystem.IronGrip;
using Content.Server._SW.TaskSystem.ParallelTask;
using Content.Server._SW.TaskSystem.ParrallelTask;
using Content.Server._SW.TaskSystem.SWAddMoneyOnCompleted;
using Content.Server.GameTicking;
using Content.Shared._SW.TaskSystem;
using Content.Shared.GameTicking;

namespace Content.Server._SW.TaskSystem.PairedObjective;

public sealed partial class SWPairedObjectiveSystem : EntitySystem
{
    [Dependency] private SWFactionGameruleSystem _factions = default!;
    [Dependency] private ServerGameTicker _ticker = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWPairedObjectiveComponent, SWTaskCheckRequirementsEvent>(OnCheck);
        SubscribeLocalEvent<SWPairedObjectiveComponent, AfterParallelTaskSpawnedEvent>(OnSpawned);
        SubscribeLocalEvent<SWPairedObjectiveComponent, SWOnTaskCompleteEvent>(OnSourceComplete, before: [typeof(SWAddMoneyOnCompletedSystem)]);
        SubscribeLocalEvent<SWPairedObjectiveCounterpartComponent, SWOnTaskCompleteEvent>(OnCounterpartComplete, before: [typeof(SWAddMoneyOnCompletedSystem)]);
        SubscribeLocalEvent<SWPairedObjectiveComponent, SWGetProgressEvent>(OnSourceProgress, after: [typeof(SWIronGripSystem)]);
        SubscribeLocalEvent<SWPairedObjectiveCounterpartComponent, SWGetProgressEvent>(OnCounterpartProgress, after: [typeof(SWIronGripSystem)]);
    }

    private void OnCheck(Entity<SWPairedObjectiveComponent> ent, ref SWTaskCheckRequirementsEvent args)
    {
        if (!TryComp<SWTaskComponent>(ent, out var task) ||
            !TryComp<SWParallelTaskComponent>(ent, out var parallel) || parallel.Faction == task.OwningFaction ||
            _factions.GetFactionEntity(parallel.Faction) is not { } faction ||
            !TryComp<SWTaskContainerComponent>(faction.Owner, out var container) ||
            container.CurrentTasks.Count >= container.MaxAmountOfTasks)
            args.Cancel();
    }

    private void OnSpawned(Entity<SWPairedObjectiveComponent> ent, ref AfterParallelTaskSpawnedEvent args)
    {
        ent.Comp.Counterpart = args.SpawnedTask;
        EnsureComp<SWPairedObjectiveCounterpartComponent>(args.SpawnedTask.Owner).Source = ent.Owner;
    }

    /// <summary>Resolves both sides exactly once. Returns false if already resolved or the pair no longer exists.</summary>
    public bool ResolveObjective(EntityUid source, bool sourceWon)
    {
        if (_ticker.RunLevel != GameRunLevel.InRound ||
            !TryComp<SWPairedObjectiveComponent>(source, out var paired) || paired.Resolved ||
            !TryComp<SWTaskComponent>(source, out var sourceTask) ||
            paired.Counterpart is not { } counterpart || TerminatingOrDeleted(counterpart.Owner))
            return false;

        paired.Resolved = true;
        paired.Won = sourceWon;
        sourceTask.Completeness = sourceWon ? 1 : 0;
        counterpart.Comp.Completeness = sourceWon ? 0 : 1;
        var loser = sourceWon ? counterpart.Owner : source;
        RemComp<SWForceCompletedTaskComponent>(loser);
        if (TryComp<SWAddMoneyOnCompletedComponent>(loser, out var money))
            money.Added = true;
        RaiseLocalEvent(sourceWon ? source : counterpart.Owner, new SWOnTaskCompleteEvent());
        return true;
    }

    private void OnSourceComplete(Entity<SWPairedObjectiveComponent> ent, ref SWOnTaskCompleteEvent args)
    {
        if (!ent.Comp.Resolved)
            ResolveObjective(ent.Owner, true);
        if (!ent.Comp.Resolved || !ent.Comp.Won)
            RestoreLoser(ent.Owner);
    }

    private void OnCounterpartComplete(Entity<SWPairedObjectiveCounterpartComponent> ent, ref SWOnTaskCompleteEvent args)
    {
        if (!TryComp<SWPairedObjectiveComponent>(ent.Comp.Source, out var paired))
        {
            RestoreLoser(ent.Owner);
            return;
        }
        if (!paired.Resolved)
            ResolveObjective(ent.Comp.Source, false);
        if (!paired.Resolved || paired.Won)
            RestoreLoser(ent.Owner);
    }

    private void RestoreLoser(EntityUid uid)
    {
        RemComp<SWForceCompletedTaskComponent>(uid);
        if (TryComp<SWTaskComponent>(uid, out var task))
            task.Completeness = 0;
        if (TryComp<SWAddMoneyOnCompletedComponent>(uid, out var money))
            money.Added = true;
    }

    private void OnSourceProgress(Entity<SWPairedObjectiveComponent> ent, ref SWGetProgressEvent args)
    {
        if (!ent.Comp.Resolved)
            return;
        args.Progress = ent.Comp.Won ? 1 : 0;
        args.Handled = true;
    }

    private void OnCounterpartProgress(Entity<SWPairedObjectiveCounterpartComponent> ent, ref SWGetProgressEvent args)
    {
        if (!TerminatingOrDeleted(ent.Comp.Source) && HasComp<SWPairedObjectiveComponent>(ent.Comp.Source))
        {
            var sourceProgress = new SWGetProgressEvent();
            RaiseLocalEvent(ent.Comp.Source, ref sourceProgress);
        }
        args.Progress = TryComp<SWPairedObjectiveComponent>(ent.Comp.Source, out var paired) &&
                        paired.Resolved && !paired.Won ? 1 : 0;
        args.Handled = true;
    }
}

using Content.Server._SW.TaskSystem.PairedObjective;
using Content.Server.GameTicking;
using Content.Shared._SW.Economy;
using Content.Shared._SW.TaskSystem;
using Content.Shared.GameTicking;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._SW.TaskSystem.IronGrip;

public sealed partial class SWIronGripSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private SWPairedObjectiveSystem _paired = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWIronGripComponent, SWTaskCheckRequirementsEvent>(OnCheck);
        SubscribeLocalEvent<SWIronGripComponent, SWTaskInitEvent>(OnInit);
        SubscribeLocalEvent<SWIronGripComponent, SWGetProgressEvent>(OnProgress);
    }

    private void OnCheck(Entity<SWIronGripComponent> ent, ref SWTaskCheckRequirementsEvent args)
    {
        if (!ValidConfiguration(ent.Comp) || CountSpires(null) < ent.Comp.RequiredSpireCount)
            args.Cancel();
    }

    private void OnInit(Entity<SWIronGripComponent> ent, ref SWTaskInitEvent args)
    {
        if (!ValidConfiguration(ent.Comp))
            return;

        var task = Comp<SWTaskComponent>(ent);
        ent.Comp.MissionInitialized = true;
        ent.Comp.LastUpdate = _timing.CurTime;
        if (CountSpires(task.OwningFaction) >= ent.Comp.RequiredSpireCount)
            ent.Comp.HoldSince = _timing.CurTime;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var tasks = EntityQueryEnumerator<SWIronGripComponent, SWTaskComponent>();
        while (tasks.MoveNext(out var uid, out var grip, out var task))
        {
            if (grip.MissionInitialized && _ticker.RunLevel == GameRunLevel.InRound)
                Advance(uid, grip, task);
        }
    }

    private void Advance(EntityUid uid, SWIronGripComponent grip, SWTaskComponent task)
    {
        if (_ticker.RunLevel != GameRunLevel.InRound || !ValidConfiguration(grip) ||
            !TryComp<SWPairedObjectiveComponent>(uid, out var paired) || paired.Resolved ||
            task.TimeOfBlocking is not { } deadline || grip.LastUpdate == _timing.CurTime)
            return;

        var now = _timing.CurTime;
        grip.LastUpdate = now;
        if (CountSpires(task.OwningFaction) < grip.RequiredSpireCount)
            grip.HoldSince = null;
        else
            grip.HoldSince ??= now;

        if (grip.HoldSince is { } since && since + grip.HoldDuration <= now &&
            since + grip.HoldDuration <= deadline)
        {
            _paired.ResolveObjective(uid, true);
            return;
        }

        if (now >= deadline)
        {
            _paired.ResolveObjective(uid, false);
            return;
        }

    }

    private void OnProgress(Entity<SWIronGripComponent> ent, ref SWGetProgressEvent args)
    {
        var task = Comp<SWTaskComponent>(ent);
        if (ent.Comp.MissionInitialized)
            Advance(ent.Owner, ent.Comp, task);
        if (!TryComp<SWPairedObjectiveComponent>(ent, out var paired))
            return;
        args.Progress = paired.Resolved && paired.Won ? 1 : 0;
        if (!paired.Resolved && ValidConfiguration(ent.Comp) && ent.Comp.HoldSince is { } since)
        {
            var fraction = (_timing.CurTime - since).TotalSeconds / ent.Comp.HoldDuration.TotalSeconds;
            args.Progress = Math.Clamp(Math.Floor(fraction * 100), 0, 99) / 100;
        }
        args.Handled = true;
    }

    private static bool ValidConfiguration(SWIronGripComponent grip)
    {
        return grip.RequiredSpireCount > 0 && grip.HoldDuration > TimeSpan.Zero;
    }

    private int CountSpires(string? faction)
    {
        if (_ticker.DefaultMap == MapId.Nullspace)
            return 0;
        var count = 0;
        var query = EntityQueryEnumerator<SWFactionSpireComponent, TransformComponent>();
        while (query.MoveNext(out _, out var spire, out var transform))
        {
            if (transform.MapID == _ticker.DefaultMap && (faction == null || spire.OwnerFaction == faction))
                count++;
        }
        return count;
    }
}

using Content.Shared._SW.DarkSide;
using Content.Shared.Clothing;
using Content.Shared.GameTicking;
using Content.Shared.Roles;

namespace Content.Server._SW.DarkSide;

public sealed class SWDarkSideCorruptionSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawn);
    }

    private void OnSpawn(PlayerSpawnCompleteEvent args)
    {
        if (args.JobId == null || !ProtoMan.TryIndex<JobPrototype>(args.JobId, out var job))
            return;

        args.Profile.Loadouts.TryGetValue(LoadoutSystem.GetJobPrototype(job.ID), out var loadout);
        var style = SWDarkSideCorruption.Resolve(ProtoMan, job, loadout);
        if (style == null)
            return;

        var component = EnsureComp<SWDarkSideCorruptionComponent>(args.Mob);
        component.Style = style;
        Dirty(args.Mob, component);
    }
}

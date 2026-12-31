using Content.Server._SW.Species;
using Content.Server.GameTicking.Rules.Components;
using Content.Server.GameTicking.Events;
using Robust.Shared.Prototypes;
using Content.Shared._SW;
using Content.Shared._SW.Species;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Shared.Player;

namespace Content.Server.GameTicking;

public sealed partial class ServerGameTicker
{
    [Dependency] private SWSpeciesAccessSystem _speciesAccess = default!;

    private bool CanSpawnSWSpecies(ICommonSession player, HumanoidCharacterProfile profile)
    {
        if (!_speciesAccess.IsAllowed(player.UserId, profile.Species))
        {
            _chatManager.DispatchServerMessage(player, Loc.GetString("sw-species-wl-denied"));
            return false;
        }
        if (SWSpeciesAccess.RequiresExplicitJobs(ProtoMan, profile.Species) && IsGameRuleActive<DeathMatchRuleComponent>())
        {
            _chatManager.DispatchServerMessage(player, Loc.GetString("sw-species-job-denied"));
            return false;
        }
        return true;
    }

    private bool CanSWSpeciesTakeJob(HumanoidCharacterProfile profile, string jobId)
    {
        if (!SWSpeciesAccess.RequiresExplicitJobs(ProtoMan, profile.Species))
            return true;
        return ProtoMan.TryIndex<JobPrototype>(jobId, out var job) &&
            SWSpeciesJobRequirement.IsJobAllowed(EntityManager, ProtoMan, job, profile);
    }

    private bool IsSWRandomSpeciesAllowed(string species) => !SWSpeciesAccess.RequiresWhitelist(ProtoMan, species);

    private bool PrepareSWSpeciesJob(ICommonSession player, HumanoidCharacterProfile character, EntityUid station, ref string? jobId)
    {
        if (!SWSpeciesAccess.RequiresExplicitJobs(ProtoMan, character.Species))
            return true;

        if (jobId == null)
        {
            var disallowed = new HashSet<ProtoId<JobPrototype>>();
            var ev = new GetDisallowedJobsEvent(player, disallowed);
            RaiseLocalEvent(ref ev);
            var bans = _banManager.GetJobBans(player.UserId);
            if (bans != null)
                disallowed.UnionWith(bans);
            // The profile being spawned can differ from the selected lobby profile.
            foreach (var job in ProtoMan.EnumeratePrototypes<JobPrototype>())
                if (!SWSpeciesJobRequirement.IsJobAllowed(EntityManager, ProtoMan, job, character))
                    disallowed.Add(job.ID);
            jobId = _stationJobs.PickBestAvailableJobWithPriority(station, character.JobPriorities, true, disallowed);
        }

        if (jobId != null && CanSWSpeciesTakeJob(character, jobId))
            return true;

        _chatManager.DispatchServerMessage(player, Loc.GetString("sw-species-job-denied"));
        return false;
    }
}

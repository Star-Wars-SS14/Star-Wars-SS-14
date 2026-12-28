using Content.Server.GameTicking.Events;
using Content.Server.Preferences.Managers;
using Content.Server.Station.Events;
using Content.Shared._SW;
using Content.Shared._SW.Species;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.Species;

/// <summary>Applies species job rules independently of role timer settings.</summary>
public sealed partial class SWSpeciesJobSystem : EntitySystem
{
    [Dependency] private IServerPreferencesManager _preferences = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<StationJobsGetCandidatesEvent>(OnCandidates);
        SubscribeLocalEvent<GetDisallowedJobsEvent>(OnDisallowed);
        SubscribeLocalEvent<IsRoleAllowedEvent>(OnRoleAllowed);
    }

    private HumanoidCharacterProfile? Profile(NetUserId user) =>
        _preferences.GetPreferences(user).SelectedCharacter as HumanoidCharacterProfile;

    private bool Allowed(ProtoId<JobPrototype> id, HumanoidCharacterProfile? profile) =>
        ProtoMan.TryIndex(id, out var job) && SWSpeciesJobRequirement.IsJobAllowed(EntityManager, ProtoMan, job, profile);

    private void OnCandidates(ref StationJobsGetCandidatesEvent ev)
    {
        var profile = Profile(ev.Player);
        if (profile == null || !SWSpeciesAccess.RequiresExplicitJobs(ProtoMan, profile.Species))
            return;
        ev.Jobs.RemoveAll(job => !Allowed(job, profile));
    }

    private void OnDisallowed(ref GetDisallowedJobsEvent ev)
    {
        var profile = Profile(ev.Player.UserId);
        if (profile == null || !SWSpeciesAccess.RequiresExplicitJobs(ProtoMan, profile.Species))
            return;
        foreach (var job in ProtoMan.EnumeratePrototypes<JobPrototype>())
            if (!SWSpeciesJobRequirement.IsJobAllowed(EntityManager, ProtoMan, job, profile))
                ev.Jobs.Add(job.ID);
    }

    private void OnRoleAllowed(ref IsRoleAllowedEvent ev)
    {
        if (ev.Jobs == null)
            return;
        var profile = ev.ActiveCharacterProfile ?? Profile(ev.Player.UserId);
        if (profile == null || !SWSpeciesAccess.RequiresExplicitJobs(ProtoMan, profile.Species))
            return;
        foreach (var job in ev.Jobs)
            if (!Allowed(job, profile))
            {
                ev.Cancelled = true;
                return;
            }
    }
}

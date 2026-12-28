using Content.Server._SW.Species;
using Content.Server.GameTicking.Rules.Components;
using Content.Shared._SW;
using Content.Shared._SW.Species;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Shared.Player;

// ReSharper disable once CheckNamespace
namespace Content.Server.GameTicking;

public sealed partial class ServerGameTicker
{
    //SW start: individual species access is independent of job whitelists.
    [Dependency] private SWSithPurebloodAccessSystem _sithAccess = default!;
    private bool CanSpawnSith(ICommonSession player, HumanoidCharacterProfile profile)
    {
        if (profile.Species != SWSithPurebloodAccess.Species)
            return true;
        if (!_sithAccess.IsAllowed(player.UserId))
        {
            _chatManager.DispatchServerMessage(player, Loc.GetString("sw-sith-wl-denied"));
            return false;
        }
        if (IsGameRuleActive<DeathMatchRuleComponent>())
        {
            _chatManager.DispatchServerMessage(player, Loc.GetString("sw-sith-job-denied"));
            return false;
        }
        return true;
    }

    private bool CanSithTakeJob(HumanoidCharacterProfile profile, string jobId)
    {
        if (profile.Species != SWSithPurebloodAccess.Species)
            return true;
        return ProtoMan.TryIndex<JobPrototype>(jobId, out var job) &&
            SWSpeciesJobRequirement.IsSithPurebloodAllowed(EntityManager, ProtoMan, job, profile);
    }
    //SW end
}

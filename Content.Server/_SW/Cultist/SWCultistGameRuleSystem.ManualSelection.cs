using System.Linq;
using Content.Server._SW.ModularSaber;
using Content.Server.Antag;
using Content.Server.Antag.Components;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Rules;
using Content.Server.Mind;
using Content.Shared._SW.ModularSaber;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Body.Events;
using Content.Shared.GameTicking;
using static Content.Shared.GameTicking.SharedGameTicker;
using Content.Shared.GameTicking.Components;
using Content.Shared.Ghost;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Objectives.Components;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Server.Player;
using Robust.Shared.Containers;
using Robust.Shared.Audio;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server._SW.Cultist;

public sealed partial class SWCultistGameRuleSystem
{
    public bool TryStartManual(IReadOnlyList<ICommonSession> players, EntityUid target, bool itemObjective, out string error)
    {
        if (!TryPrepareManual(players, target, itemObjective, out var ruleUid, out var rule, out var chosen,
                out var owner, out var manualItem, out error))
            return false;

        var template = Spawn(rule.SelectionTemplate);
        try
        {
            if (!TryComp<AntagSelectionComponent>(template, out var selection) ||
                !_antags.TryGetNextAvailableDefinition((template, selection), out var definition,
                _players.Sessions.Count(session => TryPlayer(session, out _, out _, out _))))
            {
                error = Loc.GetString("sw-cultist-test-selection-unavailable");
                return false;
            }
            foreach (var candidate in chosen)
            {
                if (!_antags.IsSessionValid((template, selection), candidate.Session, definition.Value) ||
                    !_antags.IsEntityValid(candidate.Body, definition.Value))
                {
                    error = Loc.GetString("sw-cultist-test-not-allowed", ("player", candidate.Session.Name));
                    return false;
                }
            }

            // Freeze the explicit objective before any mutation. An uncertain mutation is never retried.
            var text = itemObjective && manualItem is { } item
                ? ItemObjectiveText(item)
                : Loc.GetString("sw-cultist-objective-kill", ("target", Name(target)));
            var previousSelectionDone = rule.SelectionDone;
            var plan = new SWCultistManualPlan { Target = target, Owner = owner, ItemObjective = itemObjective, Text = text, PreviousSelectionDone = previousSelectionDone };
            rule.ManualPlan = plan;
            rule.SelectionDone = true;
            var assignedAll = AssignManualCandidates(rule, plan, chosen, template, selection, definition.Value, previousSelectionDone, out var refused);
            return FinishManualAssignment(ruleUid, rule, plan, previousSelectionDone, assignedAll, refused, out error);
        }
        finally
        {
            QueueDel(template);
        }
    }

    private bool FinishManualAssignment(EntityUid uid, SWCultistGameRuleComponent rule, SWCultistManualPlan plan,
        bool previousSelectionDone, bool assignedAll, bool refused, out string error)
    {
        error = string.Empty;
        if (refused && rule.Members.Count == 0 && plan.Unresolved.Count == 0)
        {
            rule.ManualPlan = null;
            rule.SelectionDone = previousSelectionDone;
            error = Loc.GetString("sw-cultist-test-assignment-failed", ("count", 0));
            return false;
        }
        TryPublishManual(uid, rule, plan);
        if (!assignedAll || !plan.Published || plan.Uncertain)
        {
            error = Loc.GetString(plan.Uncertain ? "sw-cultist-test-uncertain" : "sw-cultist-test-pending", ("count", rule.Members.Count));
            return false;
        }
        return true;
    }

    private bool AssignManualCandidates(SWCultistGameRuleComponent rule, SWCultistManualPlan plan,
        List<(ICommonSession Session, EntityUid Body, EntityUid Mind)> chosen, EntityUid template,
        AntagSelectionComponent selection, AntagSelectionDefinition definition, bool previousSelectionDone, out bool refused)
    {
        refused = false;
        foreach (var candidate in chosen)
        {
            // Earlier assignments may have changed a later session's body or mind.
            if (!TryPlayer(candidate.Session, out var body, out var mind, out var job) ||
                body != candidate.Body || mind != candidate.Mind || !rule.EligibleJobs.Contains(job))
            {
                refused = true;
                return false;
            }
            // Record before invoking event handlers: an exception may follow a partial mutation.
            var pending = (candidate.Mind, candidate.Body);
            plan.Unresolved.Add(pending);
            plan.Uncertain = true;
            try
            {
                TrackCultistBody(candidate.Mind, candidate.Body);
                var accepted = TryMakeCultist(rule, candidate.Body, template, selection, candidate.Session, definition, checkPref: false);
                if (!accepted)
                {
                    refused = true;
                    return false;
                }
                var hasRole = HasCultistRole(rule, candidate.Mind);
                if (hasRole == true)
                {
                    AddCultistMember(rule, candidate.Mind, candidate.Body);
                    plan.HadConfirmedRole = true;
                    plan.Unresolved.Remove(pending);
                    plan.Uncertain = plan.Unresolved.Count != 0;
                    continue;
                }
                // MakeAntag can return early without an entity even when TryMakeAntag returns true.
                refused = !_antags.IsSessionAssigned((template, selection), candidate.Session);
                return false;
            }
            finally
            {
                // The selection marker is set before any antagonist mutations. Without it,
                // no assignment needs recovery, including when the call throws before selection.
                if (!_antags.IsSessionAssigned((template, selection), candidate.Session) && plan.Unresolved.Remove(pending))
                {
                    plan.Uncertain = plan.Unresolved.Count != 0;
                    if (rule.Members.Count == 0 && !plan.Uncertain)
                    {
                        rule.ManualPlan = null;
                        rule.SelectionDone = previousSelectionDone;
                    }
                }
            }
        }
        return true;
    }

    private bool TryPrepareManual(IReadOnlyList<ICommonSession> players, EntityUid target, bool itemObjective,
        out EntityUid ruleUid, out SWCultistGameRuleComponent rule,
        out List<(ICommonSession Session, EntityUid Body, EntityUid Mind)> chosen, out EntityUid owner,
        out CultistItemTarget? manualItem, out string error)
    {
        error = string.Empty;
        ruleUid = default;
        rule = default!;
        chosen = new();
        owner = default;
        manualItem = null;
        if (GameTicker.RunLevel != GameRunLevel.InRound || players.Count is < 1 or > 2)
        {
            error = Loc.GetString("sw-cultist-test-invalid-round-or-count");
            return false;
        }

        var query = QueryActiveRules();
        if (!query.MoveNext(out ruleUid, out _, out var activeRule, out _) ||
            query.MoveNext(out _, out _, out _, out _))
        {
            error = Loc.GetString("sw-cultist-test-rule-unavailable");
            return false;
        }
        rule = activeRule;
        if (rule.Members.Count != 0 || rule.ObjectiveAssigned || rule.ManualPlan != null || rule.AutomaticSelectionPending)
        {
            error = Loc.GetString("sw-cultist-test-already-assigned");
            return false;
        }
        if (players.Select(p => p.UserId).Distinct().Count() != players.Count)
        {
            error = Loc.GetString("sw-cultist-test-duplicate");
            return false;
        }

        foreach (var player in players)
        {
            if (!TryPlayer(player, out var body, out var mind, out var job) || !rule.EligibleJobs.Contains(job) ||
                rule.PartiallyModifiedBodies.Contains(body))
            {
                error = Loc.GetString("sw-cultist-test-invalid-player", ("player", player.Name));
                return false;
            }
            chosen.Add((player, body, mind));
        }
        if (TerminatingOrDeleted(target))
        {
            error = Loc.GetString("sw-cultist-test-invalid-target");
            return false;
        }

        // Use the same candidate builder as the ordinary item objective; do not substitute an item.
        EntityUid? targetOwner = null;
        var excludedBodies = chosen.Select(candidate => candidate.Body).ToHashSet();
        if (itemObjective)
        {
            foreach (var candidate in CollectItemTargets(rule, excludedBodies))
            {
                if (candidate.Item != target)
                    continue;
                manualItem = candidate;
                targetOwner = candidate.Owner;
                break;
            }
        }
        else
        {
            foreach (var session in _players.Sessions)
            {
                if (TryPlayer(session, out var body, out _, out var job) && rule.TargetJobs.Contains(job) &&
                    !excludedBodies.Contains(body) && body == target)
                {
                    targetOwner = body;
                    break;
                }
            }
        }
        if (targetOwner is not { } selectedOwner)
        {
            error = Loc.GetString("sw-cultist-test-invalid-target");
            return false;
        }

        owner = selectedOwner;
        return true;
    }

    private bool? HasCultistRole(SWCultistGameRuleComponent rule, EntityUid mindId)
    {
        if (TerminatingOrDeleted(mindId))
            return false;
        if (!TryComp<MindComponent>(mindId, out var mind) || mind.MindRoleContainer == null)
            return null;
        foreach (var role in mind.MindRoleContainer.ContainedEntities)
        {
            if (!TerminatingOrDeleted(role) && TryComp<MetaDataComponent>(role, out var meta) &&
                meta.EntityPrototype?.ID == rule.MindRole.Id)
                return true;
        }
        return false;
    }

    private void TryPublishManual(EntityUid uid, SWCultistGameRuleComponent rule, SWCultistManualPlan plan)
    {
        if (plan.Published)
            return;
        plan.RetryAt = Timing.CurTime + TimeSpan.FromSeconds(1);
        // Retry read-only inspection when the first post-exception role inspection was inconclusive.
        for (var i = plan.Unresolved.Count - 1; i >= 0; i--)
        {
            var candidate = plan.Unresolved[i];
            var hasRole = HasCultistRole(rule, candidate.Mind);
            if (hasRole == null)
                continue;
            if (hasRole == true && !rule.Members.Any(member => member.Mind == candidate.Mind))
            {
                AddCultistMember(rule, candidate.Mind, candidate.Body);
                plan.HadConfirmedRole = true;
            }
            plan.Unresolved.RemoveAt(i);
        }
        // A previously confirmed role can disappear while publication is waiting.
        for (var i = rule.Members.Count - 1; i >= 0; i--)
        {
            var member = rule.Members[i];
            var hasRole = HasCultistRole(rule, member.Mind);
            if (hasRole == true)
                continue;
            rule.Members.RemoveAt(i);
            if (hasRole == null)
                plan.Unresolved.Add(member);
        }
        plan.Uncertain = plan.Unresolved.Count != 0;
        if (plan.Uncertain)
            return;
        if (rule.Members.Count == 0)
        {
            // Never reroll an objective once a real role was confirmed, even if it was removed later.
            if (plan.HadConfirmedRole)
                plan.Published = true;
            else
            {
                rule.ManualPlan = null;
                rule.SelectionDone = plan.PreviousSelectionDone;
            }
            return;
        }
        rule.ObjectiveText = plan.Text;
        if (!plan.TargetPrepared)
        {
            rule.ItemObjective = plan.ItemObjective;
            if (plan.ItemObjective)
                rule.TargetItem = plan.Target;
            else
            {
                // Do not reset a previously observed gib on a publication retry.
                if (rule.TargetBody == null)
                {
                    rule.TargetBody = plan.Target;
                    rule.ConfirmedTargetGib = false;
                }
                if (!TerminatingOrDeleted(plan.Target))
                    EnsureComp<SWCultistTargetBodyComponent>(plan.Target).Rule = uid;
            }
            plan.TargetPrepared = true;
        }
        plan.MainObjective ??= Spawn(rule.MainObjective);
        var main = plan.MainObjective.Value;
        Comp<SWCultistObjectiveComponent>(main).Rule = uid;
        _metadata.SetEntityName(main, plan.Text);
        _metadata.SetEntityDescription(main, plan.Text);
        plan.SurvivalObjective ??= Spawn(rule.SurvivalObjective);
        var survival = plan.SurvivalObjective.Value;
        var survivalComp = Comp<SWCultistObjectiveComponent>(survival);
        survivalComp.Rule = uid;
        survivalComp.Survival = true;
        _metadata.SetEntityName(survival, Loc.GetString("sw-cultist-objective-survive"));

        foreach (var member in rule.Members)
        {
            if (!TryComp<MindComponent>(member.Mind, out var mind) || HasCultistRole(rule, member.Mind) != true)
                return;
            try
            {
                if (!mind.Objectives.Contains(main))
                    _minds.AddObjective(member.Mind, mind, main);
                if (!mind.Objectives.Contains(survival))
                    _minds.AddObjective(member.Mind, mind, survival);
            }
            finally
            {
                // Even a partial attachment must be live if a later attachment throws.
                if (mind.Objectives.Contains(main) || mind.Objectives.Contains(survival))
                    rule.ObjectiveAssigned = true;
            }
            if (!mind.Objectives.Contains(main) || !mind.Objectives.Contains(survival))
                return;
        }
        // Objectives are active once attached; notification delivery is a separate phase.
        rule.ObjectiveAssigned = true;
        foreach (var member in rule.Members)
        {
            // The notification API has no exactly-once acknowledgement; avoid duplicate messages on exception.
            if (!plan.Briefed.Add(member.Mind))
                continue;
            SendCultistBriefing(rule, member, plan.Text);
        }

        plan.Published = true;
    }

}

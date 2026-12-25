using System.Linq;
using Content.Server.Administration.Managers;
using Content.Shared.Administration;
using Content.Shared.Antag;
using Content.Shared.Antag.Components;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server._SW.Cultist;

public sealed partial class SWCultistGameRuleSystem
{
    [Dependency] private IAdminManager _cultAdmin = default!;
    [Dependency] private SharedPopupSystem _cultPopup = default!;

    private void OnCultistVerbs(GetVerbsEvent<Verb> args)
    {
        if (GameTicker.RunLevel != GameRunLevel.InRound ||
            !TryGetSingleActiveCultistRule(out _, out _) ||
            !TryComp<ActorComponent>(args.User, out var actor) ||
            !_cultAdmin.HasAdminFlag(actor.PlayerSession, AdminFlags.Fun) ||
            !TryComp<ActorComponent>(args.Target, out _))
            return;

        var user = args.User;
        var target = args.Target;
        var session = actor.PlayerSession;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("sw-cultist-admin-verb"),
            Message = Loc.GetString("sw-cultist-admin-verb-description"),
            Category = VerbCategory.Antag,
            Icon = new SpriteSpecifier.Rsi(new ResPath("/Textures/_SW/Objects/KyberCrystals/kybercrystal.rsi"), "yellowcr"),
            Impact = LogImpact.High,
            Act = () =>
            {
                if (!TryComp<ActorComponent>(user, out var currentAdmin) || currentAdmin.PlayerSession != session ||
                    !_cultAdmin.HasAdminFlag(session, AdminFlags.Fun))
                    return;
                string result;
                try
                {
                    result = TryAdminCultist(target);
                }
                catch (Exception e)
                {
                    Log.Error($"Admin cultist assignment failed after a possible mutation: {e}");
                    result = Loc.GetString("sw-cultist-admin-uncertain");
                }
                _cultPopup.PopupEntity(result, user, session);
            },
        });
    }

    private string TryAdminCultist(EntityUid target)
    {
        var unavailable = Loc.GetString("sw-cultist-admin-unavailable");
        if (GameTicker.RunLevel != GameRunLevel.InRound ||
            !TryComp<ActorComponent>(target, out var actor) ||
            !TryPlayer(actor.PlayerSession, out var body, out var mind, out var job) || body != target)
            return unavailable;
        if (!TryGetSingleActiveCultistRule(out var uid, out var rule) || !rule.EligibleJobs.Contains(job) ||
            rule.AutomaticSelectionPending || rule.PendingObjectives != null ||
            rule.ManualPlan is { Published: false } || rule.ManualPlan is { Uncertain: true } ||
            rule.Members.Any(member => member.Mind == mind || member.Body == body) ||
            rule.PartiallyModifiedBodies.Contains(body) || HasCultistRole(rule, mind) != false)
            return unavailable;

        var existing = new List<EntityUid>();
        var seed = new SWCultistObjectiveSeed();
        string text;
        if (rule.Members.Count == 0)
        {
            var excluded = new HashSet<EntityUid> { body };
            var people = _players.Sessions.Where(s => TryPlayer(s, out var candidate, out _, out var candidateJob) &&
                candidate != body && rule.TargetJobs.Contains(candidateJob)).Select(s => s.AttachedEntity!.Value).ToList();
            var items = CollectItemTargets(rule, excluded);
            var options = new List<bool>();
            if (people.Count != 0) options.Add(false);
            if (items.Count != 0) options.Add(true);
            if (options.Count == 0)
                return Loc.GetString("sw-cultist-admin-no-target");
            else if (RobustRandom.Pick(options))
            {
                var item = RobustRandom.Pick(items);
                seed.Target = item.Item;
                seed.Item = true;
                text = ItemObjectiveText(item);
            }
            else
            {
                seed.Target = RobustRandom.Pick(people);
                text = Loc.GetString("sw-cultist-objective-kill", ("target", Name(seed.Target.Value)));
            }
        }
        else
        {
            if (!TryComp<MindComponent>(rule.Members[0].Mind, out var firstMind))
                return Loc.GetString("sw-cultist-admin-objectives");
            foreach (var prototype in rule.Objectives)
            {
                var matches = firstMind.Objectives.Where(objective => !TerminatingOrDeleted(objective) &&
                    TryComp<SWCultistObjectiveComponent>(objective, out var component) && component.Rule == uid &&
                    MetaData(objective).EntityPrototype?.ID == prototype.Id).ToList();
                if (matches.Count != 1)
                    return Loc.GetString("sw-cultist-admin-objectives");
                existing.Add(matches[0]);
            }
            if (existing.Count == 0 || rule.Members.Any(member => !TryComp<MindComponent>(member.Mind, out var other) ||
                    existing.Any(objective => !other.Objectives.Contains(objective))))
                return Loc.GetString("sw-cultist-admin-objectives");
            var main = existing.FirstOrDefault(objective => Comp<SWCultistObjectiveComponent>(objective).UseTargetText);
            if (main == default)
                return Loc.GetString("sw-cultist-admin-objectives");
            if (TryComp<SWCultistKillConditionComponent>(main, out var kill))
            {
                if (TerminatingOrDeleted(kill.Target) && !kill.ConfirmedGib)
                    return Loc.GetString("sw-cultist-admin-no-target");
                if (kill.Target == body)
                    return Loc.GetString("sw-cultist-admin-target");
                seed.Target = kill.Target;
                seed.ConfirmedGib = kill.ConfirmedGib;
            }
            else if (TryComp<SWCultistStealConditionComponent>(main, out var steal))
            {
                if (TerminatingOrDeleted(steal.Target))
                    return Loc.GetString("sw-cultist-admin-no-target");
                if (InPersonalInventory(body, steal.Target))
                    return Loc.GetString("sw-cultist-admin-target");
                seed.Target = steal.Target;
                seed.Item = true;
            }
            else if (HasComp<SWCultistUnavailableConditionComponent>(main))
                return Loc.GetString("sw-cultist-admin-no-target");
            else
                return Loc.GetString("sw-cultist-admin-objectives");
            text = Name(main);
        }

        var template = Spawn(rule.SelectionTemplate);
        try
        {
            if (!TryComp<AntagSelectionComponent>(template, out var selection) ||
                !ProtoMan.TryIndex<AntagSpecifierPrototype>(CultSpecifierManual, out var definition) ||
                !_antags.CanBeAntag(actor.PlayerSession, (template, selection), definition, checkPref: false))
                return unavailable;
            var previous = rule.SelectionDone;
            var plan = new SWCultistManualPlan { Seed = seed, Text = text, PreviousSelectionDone = previous };
            _objectiveTargets.RegisterSeed(seed);
            rule.ManualPlan = plan;
            rule.SelectionDone = true;
            if (existing.Count != 0)
            {
                var publication = new SWCultistObjectivePublication { Seed = seed, Text = text };
                foreach (var objective in existing)
                    publication.Entries.Add(new SWCultistObjectiveEntry { Entity = objective, Initialized = true,
                        Prototype = new(MetaData(objective).EntityPrototype!.ID) });
                rule.PendingObjectives = publication;
            }
            var chosen = new List<(ICommonSession Session, EntityUid Body, EntityUid Mind)> { (actor.PlayerSession, body, mind) };
            var assigned = AssignManualCandidates(rule, plan, chosen, template, selection, definition, previous, out var refused);
            if (refused && plan.Unresolved.Count == 0 && !rule.Members.Any(member => member.Mind == mind))
            {
                rule.PendingObjectives = null;
                ClearManualPlan(rule);
                rule.SelectionDone = previous;
                return unavailable;
            }
            if (!FinishManualAssignment(uid, rule, plan, previous, assigned, refused, out var error))
                return error;
            return Loc.GetString("sw-cultist-admin-success");
        }
        finally
        {
            QueueDel(template);
        }
    }
}

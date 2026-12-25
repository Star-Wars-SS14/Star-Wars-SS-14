using System.Linq;
using Content.Shared._SW.SaberEffects;
using Content.Shared.ActionBlocker;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Verbs;
using Robust.Shared.Player;

namespace Content.Server._SW.Force.Systems;

public sealed partial class SWSaberFormSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MobStateSystem _mobs = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWSaberMotionComponent, GetVerbsEvent<Verb>>(OnVerbs);
    }

    private bool CanChoose(EntityUid user, EntityUid saber)
    {
        return !TerminatingOrDeleted(user) && !TerminatingOrDeleted(saber) &&
            HasComp<ActorComponent>(user) && _mobs.IsAlive(user) &&
            HasComp<SWSaberMotionComponent>(saber) &&
            _hands.EnumerateHeld(user).Contains(saber) &&
            _blocker.CanInteract(user, saber) && _interaction.IsAccessible(user, saber) &&
            _interaction.InRangeUnobstructed(user, saber);
    }

    private void OnVerbs(Entity<SWSaberMotionComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !CanChoose(args.User, ent.Owner))
            return;

        var user = args.User;
        var current = CompOrNull<SWSaberFormComponent>(user)?.Form ?? SWSaberForm.Duel;
        var category = new VerbCategory("sw-saber-form-category", null);
        AddForm(args, user, ent.Owner, current, SWSaberForm.Duel, "sw-saber-form-duel", category);
        AddForm(args, user, ent.Owner, current, SWSaberForm.Power, "sw-saber-form-power", category);
        AddForm(args, user, ent.Owner, current, SWSaberForm.Swift, "sw-saber-form-swift", category);
    }

    private void AddForm(GetVerbsEvent<Verb> args, EntityUid user, EntityUid saber,
        SWSaberForm current, SWSaberForm form, string name, VerbCategory category)
    {
        args.Verbs.Add(new Verb
        {
            Text = current == form ? Loc.GetString("sw-saber-form-selected", ("name", Loc.GetString(name))) : Loc.GetString(name),
            Category = category,
            Act = () =>
            {
                if (!CanChoose(user, saber))
                    return;

                var component = EnsureComp<SWSaberFormComponent>(user);
                component.Form = form;
                Dirty(user, component);
            },
        });
    }
}

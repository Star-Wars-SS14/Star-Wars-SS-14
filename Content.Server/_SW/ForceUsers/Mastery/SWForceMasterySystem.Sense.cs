using System.Linq;
using System.Numerics;
using Content.Shared._SW.ForceAbilities.Mastery;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Map;

namespace Content.Server._SW.ForceUsers.Mastery;

public sealed partial class SWForceMasterySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private void OnSense(SWForceSenseEvent args)
    {
        var user = args.Performer;
        if (args.Handled || TerminatingOrDeleted(user) ||
            !TryComp<SWForceMasteryComponent>(user, out var mastery) ||
            !CanUse((user, mastery), user) ||
            mastery.Confirmed == null ||
            MetaData(args.Action.Owner).EntityPrototype is not { } prototype ||
            !mastery.Confirmed.Contains(prototype) ||
            !_actions.GetActions(user).Any(action => action.Owner == args.Action.Owner))
            return;

        var origin = _transform.GetMapCoordinates(user);
        if (origin.MapId == MapId.Nullspace)
            return;

        var found = false;
        var query = EntityQueryEnumerator<SWForceMasteryComponent, MobStateComponent>();
        while (query.MoveNext(out var candidate, out var other, out _))
        {
            if (candidate == user || TerminatingOrDeleted(candidate) || other.Ended ||
                other.Side == mastery.Side || _mobs.IsDead(candidate))
                continue;

            var position = _transform.GetMapCoordinates(candidate);
            if (position.MapId != origin.MapId ||
                Vector2.DistanceSquared(origin.Position, position.Position) > args.Radius * args.Radius)
                continue;

            found = true;
            break;
        }

        _popup.PopupEntity(Loc.GetString(found ? "sw-force-sense-found" : "sw-force-sense-none"), user, user);
        args.Handled = true;
    }
}

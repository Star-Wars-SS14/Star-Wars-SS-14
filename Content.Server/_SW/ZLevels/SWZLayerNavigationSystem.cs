using System.Collections.Generic;
using System.Numerics;
using Content.Server.Administration.Managers;
using Content.Server.GameTicking;
using Content.Shared._SW.ZLevels;
using Content.Shared.Administration;
using Content.Shared.Follower;
using Content.Shared.Follower.Components;
using Content.Shared.Ghost;
using Content.Shared.Ghost.Components;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Server._SW.ZLevels;

public sealed class SWZLayerNavigationSystem : EntitySystem
{
    [Dependency] private readonly IAdminManager _admin = default!;
    [Dependency] private readonly SharedMapSystem _maps = default!;
    [Dependency] private readonly MapLayerSystem _layers = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;
    [Dependency] private readonly FollowerSystem _followers = default!;

    [Dependency] private readonly SWZOverheadRoofSystem _roof = default!;

    public override void Initialize()
    {
        SubscribeNetworkEvent<SWZSwitchLayerEvent>(OnSwitch);
        SubscribeLocalEvent<MapRemovedEvent>(OnMapRemoved);
    }

    internal void Register(IEnumerable<MapId> members, bool editing)
    {
        foreach (var map in members)
        {
            if (!_maps.TryGetMap(map, out var uid) || !_layers.TryGetLayer(map, out _, out var level))
                continue;

            var state = EnsureComp<SWZLayerNavigationComponent>(uid.Value);
            state.Level = level;
            state.Editing = editing;
            Refresh(uid.Value, map, state);
            _roof.Rebuild(map);
        }
    }

    private void OnMapRemoved(MapRemovedEvent ev)
    {
        var maps = AllEntityQuery<SWZLayerNavigationComponent, TransformComponent>();
        while (maps.MoveNext(out var uid, out var state, out var transform))
        {
            if (uid != ev.Uid && !TerminatingOrDeleted(uid))
                Refresh(uid, transform.MapID, state, ev.MapId);
        }
    }

    private void Refresh(EntityUid uid, MapId map, SWZLayerNavigationComponent state, MapId? removing = null)
    {
        var at = new MapCoordinates(Vector2.Zero, map);
        state.HasBelow = _layers.TryOffsetLayer(at, -1, out var below) && below.MapId != removing;
        state.HasAbove = _layers.TryOffsetLayer(at, 1, out var above) && above.MapId != removing;
        Dirty(uid, state);
    }

    private void OnSwitch(SWZSwitchLayerEvent request, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (session.AttachedEntity is { } viewer && TryGetEntity(request.CurrentMap, out var expectedMap))
        {
            TrySwitch(viewer, expectedMap.Value, request.Step,
                _admin.HasAdminFlag(session, AdminFlags.Mapping),
                _admin.HasAdminFlag(session, AdminFlags.Admin));
        }
    }

    internal bool TrySwitch(EntityUid viewer, EntityUid expectedMap, int step, bool canMap, bool canAdmin = false)
    {
        if (step is not (-1 or 1) ||
            TerminatingOrDeleted(viewer) ||
            !TryComp<GhostComponent>(viewer, out var ghost) ||
            !_maps.TryGetMap(Transform(viewer).MapID, out var map) || map != expectedMap ||
            !TryComp<SWZLayerNavigationComponent>(map, out var state))
            return false;

        if (state.Editing)
        {
            if (!canMap || MetaData(viewer).EntityPrototype?.ID != ServerGameTicker.AdminObserverPrototypeName.Id)
                return false;
        }
        else if (ghost.CanReturnToBody &&
                 (!canAdmin || MetaData(viewer).EntityPrototype?.ID != ServerGameTicker.AdminObserverPrototypeName.Id))
        {
            // Returning ghosts can switch only as authorized admin observers.
            return false;
        }

        var current = _transform.GetMapCoordinates(viewer);
        if (!_layers.TryOffsetLayer(current, step, out var target))
            return false;

        // A followed mob must not drag the camera back to the previous layer.
        if (TryComp<FollowerComponent>(viewer, out var follow))
            _followers.StopFollowingEntity(viewer, follow.Following);
        _transform.SetMapCoordinates(viewer, target);
        if (TryComp<PhysicsComponent>(viewer, out var body))
            _physics.SetLinearVelocity(viewer, Vector2.Zero, body: body);
        return true;
    }
}

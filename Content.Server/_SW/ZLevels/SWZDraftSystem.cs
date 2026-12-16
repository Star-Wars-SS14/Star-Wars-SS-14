using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using Content.Server.Administration.Managers;
using Content.Server.GameTicking;
using Content.Server.Mapping;
using Content.Shared._SW.ZLevels;
using Content.Shared.Administration;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._SW.ZLevels;

/// <summary>Owns private, paused editor workspaces. Gameplay maps are never registered here.</summary>
public sealed partial class SWZDraftSystem : EntitySystem
{
    private const int MaxLevels = 16;
    [Dependency] private readonly IAdminManager _admin = default!;
    [Dependency] private readonly IResourceManager _resources = default!;
    [Dependency] private readonly MapLoaderSystem _loader = default!;
    [Dependency] private readonly SharedMapSystem _maps = default!;
    [Dependency] private readonly ITileDefinitionManager _tiles = default!;
    [Dependency] private readonly MapLayerSystem _layers = default!;
    [Dependency] private readonly SWZLayerNavigationSystem _navigation = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly MappingSystem _mapping = default!;

    private sealed record Workspace(NetUserId Owner, Dictionary<int, MapId> Levels)
    {
        public bool Incomplete;
    }
    internal sealed record Manifest(int Version, int ActiveLevel, float X, float Y, int[] Levels, string? SourceHash = null,
        Dictionary<int, string>? LevelHashes = null);

    internal sealed record Revision(ResPath Directory, Manifest Data);

    private readonly Dictionary<MapId, Workspace> _workspaces = new();
    private readonly Dictionary<NetUserId, TimeSpan> _nextRequest = new();

    public override void Initialize()
    {
        SubscribeNetworkEvent<SWZDraftRequest>(OnRequest);
        SubscribeLocalEvent<MapStackSaveCommandEvent>(OnNativeSave);
        SubscribeLocalEvent<MapRemovedEvent>(ev =>
        {
            if (!_workspaces.Remove(ev.MapId, out var work))
                return;
            work.Incomplete = true;
            foreach (var level in work.Levels.Where(pair => pair.Value == ev.MapId).Select(pair => pair.Key).ToArray())
                work.Levels.Remove(level);
            // Remaining floors stay usable so the owner can open a recovery snapshot.
            _navigation.Register(work.Levels.Values, editing: true);
        });
    }

    internal bool Register(NetUserId owner, Dictionary<int, MapId> levels)
    {
        if (!levels.ContainsKey(0) || levels.Count > MaxLevels ||
            levels.Values.Any(map => !Editable(map) || _workspaces.ContainsKey(map)))
            return false;
        var workspace = new Workspace(owner, new Dictionary<int, MapId>(levels));
        foreach (var member in workspace.Levels.Values)
            _workspaces.Add(member, workspace);
        _navigation.Register(workspace.Levels.Values, editing: true);
        return true;
    }

    internal bool IsWorkspaceOwner(NetUserId owner, MapId map) =>
        _workspaces.TryGetValue(map, out var work) && work.Owner == owner;

    private bool Editable(MapId map) => _maps.MapExists(map) && _maps.IsPaused(map) && !_maps.IsInitialized(map);

    private bool TryWorkspace(NetUserId owner, MapId map, out Workspace workspace)
    {
        if (_workspaces.TryGetValue(map, out var candidate) && candidate.Owner == owner &&
            candidate.Levels.Values.All(Editable))
        {
            workspace = candidate;
            return true;
        }

        workspace = default!;
        return false;
    }

    private void OnRequest(SWZDraftRequest request, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (!_admin.HasAdminFlag(session, AdminFlags.Mapping) ||
            session.AttachedEntity is not { } actor || TerminatingOrDeleted(actor) ||
            MetaData(actor).EntityPrototype?.ID != ServerGameTicker.AdminObserverPrototypeName.Id)
            return;

        var at = _transform.GetMapCoordinates(actor);
        if (!_maps.TryGetMap(at.MapId, out var active) || GetNetEntity(active.Value) != request.CurrentMap ||
            !TryWorkspace(session.UserId, at.MapId, out _))
        {
            RaiseNetworkEvent(new SWZDraftResult(Loc.GetString("sw-zdraft-not-owner")), session);
            return;
        }

        var now = _timing.CurTime;
        if (_nextRequest.TryGetValue(session.UserId, out var next) && next > now)
        {
            RaiseNetworkEvent(new SWZDraftResult(Loc.GetString("sw-zdraft-throttled")), session);
            return;
        }
        _nextRequest[session.UserId] = now + TimeSpan.FromSeconds(1);

        var message = "sw-zdraft-failure";
        switch (request.Action)
        {
            case SWZDraftAction.AddBelow:
            case SWZDraftAction.AddAbove:
                var step = request.Action == SWZDraftAction.AddAbove ? 1 : -1;
                if (TryAddLevel(session.UserId, at, step, out _) &&
                    _navigation.TrySwitch(actor, active.Value, step, canMap: true))
                    message = "sw-zdraft-added";
                break;
            case SWZDraftAction.Save:
                if (TrySave(session.UserId, at))
                    message = "sw-zdraft-saved";
                break;
            case SWZDraftAction.OpenLatest:
                if (TryOpenLatest(session.UserId, out var entry, out var older))
                {
                    _mapping.ActivateDraftAutosave(session.UserId, entry.MapId);
                    _transform.SetMapCoordinates(actor, entry);
                    _transform.AttachToGridOrMap(actor);
                    message = older ? "sw-zdraft-opened-older" : "sw-zdraft-opened";
                }
                else
                {
                    message = "sw-zdraft-no-save";
                }
                break;
        }
        RaiseNetworkEvent(new SWZDraftResult(Loc.GetString(message)), session);
    }

    internal bool TryAddLevel(NetUserId owner, MapCoordinates current, int step, out MapCoordinates target)
    {
        target = default;
        if (step is not (-1 or 1) ||
            !TryWorkspace(owner, current.MapId, out var work) || work.Incomplete || work.Levels.Count >= MaxLevels ||
            !_layers.TryGetLayer(current.MapId, out var root, out var level))
            return false;

        var next = (long) level + step;
        if (next is < int.MinValue or > int.MaxValue || work.Levels.ContainsKey((int) next))
            return false;
        var nextLevel = (int) next;

        // Only static unit grids participate. A brand-new empty mapping map has no grid yet.
        var rootGrids = _maps.GetAllGrids(root).ToArray();
        var origin = Vector2.Zero;
        if (rootGrids.Length > 0)
        {
            var aligned = rootGrids.FirstOrDefault(grid =>
                grid.Comp.TileSize == 1 && Math.Abs(_transform.GetWorldRotation(grid.Owner).Theta) < 0.0001);
            if (aligned.Comp == null)
                return false;
            origin = _transform.GetWorldPosition(aligned.Owner);
        }

        _maps.CreateMap(out var member, runMapInit: false);
        var complete = false;
        try
        {
            var grid = _maps.CreateGridEntity(member);
            _transform.SetWorldPosition(grid.Owner, origin);
            var local = current.Position - origin;
            _maps.SetTile(grid, new Vector2i((int)MathF.Floor(local.X), (int)MathF.Floor(local.Y)),
                new Tile(_tiles["Plating"].TileId));

            if (!_layers.TryAddLayer(root, nextLevel, member))
                return false;
            work.Levels.Add(nextLevel, member);
            _workspaces.Add(member, work);
            _navigation.Register(work.Levels.Values, editing: true);
            target = new MapCoordinates(current.Position, member);
            complete = true;
            return true;
        }
        finally
        {
            if (!complete)
                _maps.DeleteMap(member);
        }
    }

}

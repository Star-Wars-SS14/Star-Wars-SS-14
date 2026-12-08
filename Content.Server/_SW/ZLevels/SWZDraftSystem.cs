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
public sealed class SWZDraftSystem : EntitySystem
{
    private const int MaxLevels = 16;
    [Dependency] private readonly IAdminManager _admin = default!;
    [Dependency] private readonly IResourceManager _resources = default!;
    [Dependency] private readonly MapLoaderSystem _loader = default!;
    [Dependency] private readonly SharedMapSystem _maps = default!;
    [Dependency] private readonly IMapManager _mapManager = default!;
    [Dependency] private readonly ITileDefinitionManager _tiles = default!;
    [Dependency] private readonly MapLayerSystem _layers = default!;
    [Dependency] private readonly SWZLayerNavigationSystem _navigation = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

    private sealed record Workspace(NetUserId Owner, Dictionary<int, MapId> Levels);
    internal sealed record Manifest(int Version, int ActiveLevel, float X, float Y, int[] Levels, string? SourceHash = null);

    internal sealed record Revision(ResPath Directory, Manifest Data);

    private readonly Dictionary<MapId, Workspace> _workspaces = new();
    private readonly Dictionary<NetUserId, TimeSpan> _nextRequest = new();

    public override void Initialize()
    {
        SubscribeNetworkEvent<SWZDraftRequest>(OnRequest);
        SubscribeLocalEvent<MapStackSaveCommandEvent>(OnNativeSave);
        SubscribeLocalEvent<MapRemovedEvent>(ev => _workspaces.Remove(ev.MapId));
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
            MetaData(actor).EntityPrototype?.ID != GameTicker.AdminObserverPrototypeName.Id)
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
                if (TryOpenLatest(session.UserId, out var entry))
                {
                    _transform.SetMapCoordinates(actor, entry);
                    _transform.AttachToGridOrMap(actor);
                    message = "sw-zdraft-opened";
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
            !TryWorkspace(owner, current.MapId, out var work) || work.Levels.Count >= MaxLevels ||
            !_layers.TryGetLayer(current.MapId, out var root, out var level))
            return false;

        var next = (long) level + step;
        if (next is < int.MinValue or > int.MaxValue || work.Levels.ContainsKey((int) next))
            return false;
        var nextLevel = (int) next;

        // Only static unit grids participate. A brand-new empty mapping map has no grid yet.
        var rootGrids = _mapManager.GetAllGrids(root).ToArray();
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
            var grid = _mapManager.CreateGridEntity(member);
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

    private void OnNativeSave(MapStackSaveCommandEvent ev)
    {
        if (!_layers.IsStacked(ev.Map) || !_layers.TryGetLayer(ev.Map, out var root, out _))
            return;

        ev.Handled = true;
        if (!_workspaces.TryGetValue(ev.Map, out var work) ||
            ev.Sender is { } caller && caller.UserId != work.Owner ||
            !TryNativePath(ev.Path, out var file, out var key) ||
            !TryWorkspace(work.Owner, ev.Map, out _))
            return;

        try
        {
            // Keep the precise savemap path and a normal standalone Z0 YAML for existing tools.
            if (!_loader.TrySaveMap(root, file) || ReadHash(file) is not { } hash)
                return;
            var at = ev.Sender?.AttachedEntity is { } mapper && Transform(mapper).MapID == ev.Map
                ? _transform.GetMapCoordinates(mapper)
                : new MapCoordinates(default, ev.Map);
            ev.Succeeded = TrySave(work.Owner, at, key, hash);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Could not save mapped Z stack: {ex.Message}");
        }
    }

    internal Revision? FindNativeSave(NetUserId owner, ResPath file)
    {
        if (!TryNativePath(file, out var canonical, out var key) ||
            FindLatest(owner, key) is not { Data.SourceHash: { } expected } latest)
            return null;

        // A subsequent ordinary single-floor save at the same path invalidates the old companion.
        return ReadHash(canonical) == expected ? latest : null;
    }

    private static bool TryNativePath(ResPath input, out ResPath canonical, out string key)
    {
        canonical = input.ToRootedPath().Clean();
        key = canonical.CanonPath.TrimStart('/');
        return key.Length is > 0 and <= 512 &&
               !canonical.EnumerateSegments().Any(segment => segment == "..");
    }

    private string? ReadHash(ResPath path)
    {
        var store = _resources.UserData;
        if (!store.Exists(path))
            return null;
        try
        {
            using var stream = store.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return Convert.ToHexString(SHA256.HashData(stream));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Could not read map file: {ex.Message}");
            return null;
        }
    }

    internal bool TrySave(NetUserId owner, MapCoordinates current, string path = "", string? sourceHash = null)
    {
        if (!TryDraftRoot(owner, path, out var root) ||
            !TryWorkspace(owner, current.MapId, out var work) ||
            !_layers.TryGetLayer(current.MapId, out _, out var level))
            return false;

        var store = _resources.UserData;
        var directory = root / (DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture) +
                                             "-" + Guid.NewGuid().ToString("N"));
        try
        {
            store.CreateDir(directory);
            foreach (var (z, map) in work.Levels)
            {
                if (!_loader.TrySaveMap(map, LevelPath(directory, z)))
                    return false;
            }
            // Publish the manifest last. An interrupted save does not replace the previous good revision.
            using var file = store.Open(directory / "stack.json", FileMode.CreateNew, FileAccess.Write, FileShare.None);
            JsonSerializer.Serialize(file, new Manifest(1, level, current.Position.X, current.Position.Y,
                work.Levels.Keys.OrderBy(x => x).ToArray(), sourceHash));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Could not save Z draft: {ex.Message}");
            return false;
        }
    }

    internal bool TryOpenLatest(NetUserId owner, out MapCoordinates entry, string path = "")
    {
        entry = default;
        foreach (var revision in ReadRevisions(owner, path))
        {
            if (!TryLoadRevision(revision, out var loaded))
                continue;

            if (Register(owner, loaded))
            {
                var data = revision.Data;
                entry = new MapCoordinates(new Vector2(data.X, data.Y), loaded[data.ActiveLevel]);
                return true;
            }

            foreach (var map in loaded.Values)
                _maps.DeleteMap(map);
        }
        return false;
    }

    internal Revision? FindLatest(NetUserId owner, string path) => ReadRevisions(owner, path).FirstOrDefault();

    private IEnumerable<Revision> ReadRevisions(NetUserId owner, string path)
    {
        var store = _resources.UserData;
        if (!TryDraftRoot(owner, path, out var root) || !store.IsDir(root))
            yield break;

        foreach (var name in store.DirectoryEntries(root).OrderByDescending(x => x, StringComparer.Ordinal).Take(32))
        {
            // Only accept generated revision directories under the validated save path.
            if (name.Length != 50 || name[17] != '-' ||
                !name.AsSpan(0, 17).ToString().All(char.IsAsciiDigit) ||
                !Guid.TryParseExact(name.AsSpan(18), "N", out _))
                continue;

            var directory = root / name;
            var manifestPath = directory / "stack.json";
            if (!store.Exists(manifestPath))
                continue;

            Manifest? manifest;
            try
            {
                using var file = store.Open(manifestPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (file.Length > 8192)
                    continue;
                manifest = JsonSerializer.Deserialize<Manifest>(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                continue;
            }

            if (manifest is not { Version: 1, Levels: { Length: > 0 and <= MaxLevels } levels } ||
                !float.IsFinite(manifest.X) || !float.IsFinite(manifest.Y) ||
                !levels.Contains(0) || !levels.Contains(manifest.ActiveLevel) ||
                levels.Distinct().Count() != levels.Length ||
                levels.Any(z => !store.Exists(LevelPath(directory, z))))
                continue;
            yield return new Revision(directory, manifest);
        }
    }

    internal bool TryLoadRevision(Revision revision, out Dictionary<int, MapId> loaded, MapId? rootOverride = null)
    {
        var (directory, manifest) = revision;
        loaded = new Dictionary<int, MapId>();
        var complete = false;
        try
        {
            var options = DeserializationOptions.Default with { InitializeMaps = false, StoreYamlUids = true };
            if (rootOverride is { } existing)
                loaded.Add(0, existing);
            foreach (var level in manifest.Levels)
            {
                if (level == 0 && rootOverride != null)
                    continue;
                if (!_loader.TryLoadMap(LevelPath(directory, level), out var map, out _, options))
                    return false;
                loaded.Add(level, map.Value.Comp.MapId);
            }
            foreach (var (level, map) in loaded)
            {
                if (level != 0 && !_layers.TryAddLayer(loaded[0], level, map))
                    return false;
            }
            complete = true;
            return true;
        }
        finally
        {
            if (!complete)
                foreach (var map in loaded.Values)
                    if (map != rootOverride)
                        _maps.DeleteMap(map);
        }
    }

    private static bool TryDraftRoot(NetUserId owner, string? path, out ResPath root)
    {
        root = new ResPath($"/Mapping/ZDrafts/{owner.UserId:N}");
        if (path == null || path.Length > 512)
            return false;
        if (path.Length == 0)
            return true;

        // Resource paths accepted by savemap are the key. The digest keeps them
        // out of private revision directory names and preserves distinct spellings.
        var digest = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(path)));
        root /= "native";
        root /= digest;
        return true;
    }

    private static ResPath LevelPath(ResPath directory, int level) =>
        directory / ("z" + level.ToString(CultureInfo.InvariantCulture) + ".yml");
}

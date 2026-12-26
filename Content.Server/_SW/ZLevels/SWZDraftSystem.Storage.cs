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

public sealed partial class SWZDraftSystem
{
    private void OnNativeSave(MapStackSaveCommandEvent ev)
    {
        // Do not save an incomplete workspace as an ordinary one-floor map.
        if ((!_workspaces.TryGetValue(ev.Map, out var known) || !known.Incomplete && known.Levels.Count <= 1) &&
            !_layers.IsStacked(ev.Map))
            return;

        ev.Handled = true;
        if (!_layers.TryGetLayer(ev.Map, out var root, out _))
            return;
        if (!_workspaces.TryGetValue(ev.Map, out var work) ||
            ev.Sender is { } caller && caller.UserId != work.Owner ||
            !TryNativePath(ev.Path, out var file, out var key) ||
            !TryWorkspace(work.Owner, ev.Map, out _))
            return;

        var store = _resources.UserData;
        // Both files live in the destination directory, so physical publication stays on one filesystem.
        var staging = file.Directory / ($".swz-{Guid.NewGuid():N}.yml");
        try
        {
            if (!_maps.TryGetMap(root, out var map))
                return;
            store.CreateDir(staging.Directory);
            // The same unique marker at both ends survives loss of either end.
            var marker = $"# SW Z-stack revision {Guid.NewGuid():N}";
            using (var writer = store.OpenWriteText(staging))
            {
                writer.WriteLine(marker);
                if (!_loader.TrySaveMap(map.Value, writer))
                    return;
                writer.WriteLine();
                writer.WriteLine(marker);
            }
            if (ReadHash(staging) is not { } hash)
                return;
            var at = ev.Sender?.AttachedEntity is { } mapper && Transform(mapper).MapID == ev.Map
                ? _transform.GetMapCoordinates(mapper)
                : new MapCoordinates(default, ev.Map);
            if (!TrySave(work.Owner, at, key, hash))
                return;
            PublishNative(store, staging, file);
            ev.Succeeded = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException ||
                                   store is VirtualWritableDirProvider && ex is ArgumentException)
        {
            Log.Warning($"Could not save mapped Z stack: {ex.Message}");
        }
        finally
        {
            try
            {
                if (store.Exists(staging))
                    store.Delete(staging);
            }
            catch (Exception ex)
            {
                // Cleanup must not hide the original error or turn a successful publish into a failure.
                Log.Error($"Could not remove temporary Z map {staging}: {ex}");
            }
        }
    }

    private void PublishNative(IWritableDirProvider store, ResPath staging, ResPath destination)
    {
        if (store.RootDir is { } root)
        {
            // Mirror WritableDirProvider's rooted path validation, including a separator boundary.
            var baseDir = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                          + Path.DirectorySeparatorChar;
            string FullPath(ResPath path)
            {
                var relative = path.ToRelativeSystemPath();
                var full = Path.GetFullPath(Path.Join(baseDir, relative));
                if (!full.StartsWith(baseDir, StringComparison.Ordinal))
                    throw new InvalidOperationException($"Resource path escapes user data: {path}");
                return full;
            }

            File.Move(FullPath(staging), FullPath(destination), overwrite: true);
            return;
        }

        if (store is not VirtualWritableDirProvider)
            throw new IOException("Native stack save requires a supported writable provider.");
        if (!store.Exists(destination))
        {
            store.Rename(staging, destination);
            return;
        }

        var backup = destination.Directory / ($".swz-backup-{Guid.NewGuid():N}.yml");
        store.Rename(destination, backup);
        try
        {
            store.Rename(staging, destination);
        }
        catch
        {
            try
            {
                store.Rename(backup, destination);
            }
            catch (Exception ex)
            {
                // Keep the backup for recovery if restoration itself fails.
                Log.Error($"Could not restore native Z map {destination}; backup at {backup}: {ex}");
            }
            throw;
        }

        try
        {
            store.Delete(backup);
        }
        catch (Exception ex)
        {
            Log.Error($"Could not remove native Z map backup {backup}: {ex}");
        }
    }

    // Cross-account access is restricted to the exact published path and hash.
    internal Revision? FindNativeSave(NetUserId owner, ResPath file)
    {
        if (!TryNativePath(file, out var canonical, out var key) || ReadHash(canonical) is not { } hash)
            return null;

        var own = ReadRevisions(owner, key, all: true)
            .FirstOrDefault(revision => revision.Data.SourceHash == hash);
        if (own != null || !key.StartsWith("upload/", StringComparison.OrdinalIgnoreCase))
            return own;

        var store = _resources.UserData;
        var owners = new ResPath("/Mapping/ZDrafts");
        try
        {
            if (!store.IsDir(owners))
                return null;
            foreach (var name in store.DirectoryEntries(owners))
            {
                if (!Guid.TryParseExact(name, "N", out var account))
                    continue;
                var match = ReadRevisions(new NetUserId(account), key, all: true)
                    .FirstOrDefault(revision => revision.Data.SourceHash == hash);
                if (match != null)
                    return match;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Could not inspect published Z stack: {ex.Message}");
        }
        return null;
    }

    internal bool IsNativeStack(ResPath file)
    {
        if (!TryNativePath(file, out var canonical, out _))
            return true;
        var store = _resources.UserData;
        if (!store.Exists(canonical))
            return false;
        try
        {
            using var stream = _resources.UserData.Open(canonical, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var reader = new StreamReader(stream);
            // New saves start with a marker; old saves have only the footer.
            if (reader.ReadLine()?.StartsWith("# SW Z-stack revision ", StringComparison.Ordinal) == true)
                return true;
            if (stream.CanSeek)
            {
                reader.DiscardBufferedData();
                stream.Seek(-Math.Min(stream.Length, 4096), SeekOrigin.End);
            }
            return reader.ReadToEnd().Contains("\n# SW Z-stack revision ", StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    internal static bool IsAllowedNativePath(ResPath input) => TryNativePath(input, out _, out _);

    private static bool TryNativePath(ResPath input, out ResPath canonical, out string key)
    {
        canonical = input.ToRootedPath().Clean();
        key = canonical.CanonPath.TrimStart('/');
        if (key.Length is 0 or > 512 || !ResPath.IsValidPath(input.CanonPath) ||
            input.EnumerateSegments().Any(segment => segment is "." or ".."))
            return false;

        var invalid = Path.GetInvalidFileNameChars();
        if (key.Equals("Mapping/ZDrafts", StringComparison.OrdinalIgnoreCase) ||
            key.StartsWith("Mapping/ZDrafts/", StringComparison.OrdinalIgnoreCase))
            return false;
        return !canonical.EnumerateSegments().Any(segment =>
            segment.StartsWith("..", StringComparison.Ordinal) ||
            segment.IndexOfAny(invalid) >= 0 ||
            OperatingSystem.IsWindows() &&
            (segment.Contains(':') || segment.EndsWith(' ') || segment.EndsWith('.')));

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

    internal bool TrySave(NetUserId owner, MapCoordinates current, string path = "", string? sourceHash = null, bool autosave = false)
    {
        if (!TryDraftRoot(owner, path, out var root) ||
            !TryWorkspace(owner, current.MapId, out var work) || work.Incomplete ||
            !_layers.TryGetLayer(current.MapId, out _, out var level))
            return false;

        var store = _resources.UserData;
        if (autosave)
            root /= "auto";
        var directory = root / (DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture) +
                                             "-" + Guid.NewGuid().ToString("N"));
        var complete = false;
        try
        {
            store.CreateDir(directory);
            var hashes = new Dictionary<int, string>();
            foreach (var (z, map) in work.Levels)
            {
                var levelPath = LevelPath(directory, z);
                if (!_loader.TrySaveMap(map, levelPath) || ReadHash(levelPath) is not { } hash)
                    return false;
                hashes.Add(z, hash);
            }
            // Publish the manifest last. An interrupted save does not replace the previous good revision.
            using (var file = store.Open(directory / "stack.json", FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(file, new Manifest(1, level, current.Position.X, current.Position.Y,
                    work.Levels.Keys.OrderBy(x => x).ToArray(), sourceHash, hashes));
            complete = true;
            if (autosave)
                PruneAutosaves(root);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException ||
                                   store is VirtualWritableDirProvider && ex is ArgumentException)
        {
            Log.Warning($"Could not save Z draft: {ex.Message}");
            return false;
        }
        finally
        {
            if (!complete)
            {
                try { store.Delete(directory); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Log.Warning($"Could not remove incomplete Z draft: {ex.Message}");
                }
            }
        }
    }

    internal bool TryOpenLatest(NetUserId owner, out MapCoordinates entry, string path = "") =>
        TryOpenLatest(owner, out entry, out _, path);

    internal bool TryOpenLatest(NetUserId owner, out MapCoordinates entry, out bool older, string path = "")
    {
        entry = default;
        older = false;
        var newest = path.Length == 0 ? LatestPrivateRevisionName(owner) : null;
        // Named saves are published only when their standalone Z0 hash matches.
        IEnumerable<Revision> revisions = path.Length == 0
            ? ReadRevisions(owner, path).Concat(ReadRevisions(owner, path, autosave: true))
                .OrderByDescending(revision => revision.Directory.Filename, StringComparer.Ordinal)
            : FindNativeSave(owner, new ResPath(path)) is { } published ? [published] : Array.Empty<Revision>();
        foreach (var revision in revisions)
        {
            if (!TryLoadRevision(revision, out var loaded))
                continue;

            if (Register(owner, loaded))
            {
                var data = revision.Data;
                entry = new MapCoordinates(new Vector2(data.X, data.Y), loaded[data.ActiveLevel]);
                older = newest != null && string.CompareOrdinal(revision.Directory.Filename, newest) < 0;
                return true;
            }

            foreach (var map in loaded.Values)
                _maps.DeleteMap(map);
        }
        return false;
    }

    // Include damaged/incomplete directories: ReadRevisions intentionally skips
    // those, but the mapper must be told when recovery falls back past one.
    private string? LatestPrivateRevisionName(NetUserId owner)
    {
        if (!TryDraftRoot(owner, "", out var root))
            return null;
        var store = _resources.UserData;
        string? newest = null;
        try
        {
            foreach (var directory in new[] { root, root / "auto" })
            {
                if (!store.IsDir(directory))
                    continue;
                foreach (var name in store.DirectoryEntries(directory))
                {
                    if (name.Length != 50 || name[17] != '-' ||
                        !name.AsSpan(0, 17).ToString().All(char.IsAsciiDigit) ||
                        !Guid.TryParseExact(name.AsSpan(18), "N", out _) ||
                        !store.IsDir(directory / name))
                        continue;
                    if (newest == null || string.CompareOrdinal(name, newest) > 0)
                        newest = name;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Could not inspect Z draft recovery history: {ex.Message}");
        }
        return newest;
    }

    internal Revision? FindLatest(NetUserId owner, string path) => path.Length == 0
        ? ReadRevisions(owner, path).FirstOrDefault()
        : FindNativeSave(owner, new ResPath(path));

    private IEnumerable<Revision> ReadRevisions(NetUserId owner, string path, bool all = false, bool autosave = false)
    {
        var store = _resources.UserData;
        if (!TryDraftRoot(owner, path, out var root))
            yield break;
        if (autosave)
            root /= "auto";
        if (!store.IsDir(root))
            yield break;

        var names = store.DirectoryEntries(root).OrderByDescending(x => x, StringComparer.Ordinal);
        foreach (var name in all ? names : names.Take(32))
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
            // Older snapshots have no per-floor hashes; their structure and loader
            // validation remain compatible. New snapshots verify every floor.
            if (manifest.LevelHashes is { } hashes &&
                (hashes.Count != manifest.Levels.Length ||
                 manifest.Levels.Any(z => !hashes.TryGetValue(z, out var hash) ||
                                          ReadHash(LevelPath(directory, z)) != hash)))
                return false;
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

    // A failed full-stack snapshot must not fall through to a single-floor save.
    internal bool TryAutosave(MapId map, out bool saved)
    {
        saved = false;
        if (!_workspaces.TryGetValue(map, out var work) || !work.Incomplete && work.Levels.Count <= 1)
            return false;
        saved = TrySave(work.Owner, new MapCoordinates(default, map), autosave: true);
        return true;
    }

    private void PruneAutosaves(ResPath root)
    {
        const long budget = 512L * 1024 * 1024;
        const int maxRevisions = 5;
        try
        {
            var store = _resources.UserData;
            long total = 0;
            var kept = 0;
            foreach (var name in store.DirectoryEntries(root).OrderByDescending(x => x, StringComparer.Ordinal))
            {
                if (name.Length != 50 || name[17] != '-' ||
                    !name.AsSpan(0, 17).ToString().All(char.IsAsciiDigit) ||
                    !Guid.TryParseExact(name.AsSpan(18), "N", out _))
                    continue;

                var directory = root / name;
                long size = 0;
                foreach (var fileName in store.DirectoryEntries(directory))
                {
                    var path = directory / fileName;
                    if (store.IsDir(path))
                        continue;
                    using var file = store.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                    size += file.Length;
                }

                // Keep at least the newest complete snapshot even if it exceeds the budget.
                if (kept > 0 && (kept >= maxRevisions || size > budget - total))
                    store.Delete(directory);
                else
                {
                    total += size;
                    kept++;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Could not prune Z autosaves: {ex.Message}");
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

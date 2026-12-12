using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Shared._SW.ZLevels;
using Content.Shared.Interaction;
using Content.Shared.Physics;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.Server._SW.ZLevels;

/// <summary>Approximates light transmitted through marked openings between adjacent maps.</summary>
public sealed class SWZPortalLightSystem : EntitySystem
{
    private const string ProxyPrototype = "SWZTransmittedLight";
    private const float Interval = 0.15f;
    private const float Transmission = 0.6f;
    private const float ProxyRadius = 3f;
    private const float MaxEnergy = 0.65f;
    private const int MaxOpenings = 256;

    [Dependency] private readonly MapLayerSystem _layers = default!;
    [Dependency] private readonly SharedMapSystem _maps = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SharedContainerSystem _containers = default!;
    [Dependency] private readonly SharedInteractionSystem _interaction = default!;
    [Dependency] private readonly SharedPointLightSystem _lights = default!;
    [Dependency] private readonly SWZShaftSystem _shafts = default!;
    [Dependency] private readonly ITileDefinitionManager _tiles = default!;

    private readonly Dictionary<(MapId Map, Vector2 Position), EntityUid> _proxies = new();
    private readonly HashSet<(MapId Upper, MapId Lower, Vector2 Position)> _openings = new();
    private readonly Dictionary<MapId, List<(EntityUid Owner, PointLightComponent Light, Vector2 Position)>> _sources = new();
    private readonly HashSet<(MapId Map, Vector2 Position)> _active = new();
    private readonly HashSet<MapId> _relevantMaps = new();
    private readonly Dictionary<(MapId Map, Vector2 Position), Vector3> _contributions = new();
    private readonly Dictionary<(MapId Map, Vector2 Position), Vector3> _lastRgb = new();
    private float _elapsed;

    public override void Update(float frameTime)
    {
        _elapsed += frameTime;
        if (_elapsed < Interval)
            return;
        _elapsed = 0f;
        CollectOpenings();
        _sources.Clear();
        _active.Clear();
        _relevantMaps.Clear();
        _contributions.Clear();
        foreach (var (upper, lower, _) in _openings)
        {
            _relevantMaps.Add(upper);
            _relevantMaps.Add(lower);
        }
        if (_openings.Count > 0)
        {
            var query = EntityQueryEnumerator<PointLightComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var light, out var xform))
            {
                var map = xform.MapID;
                if (!_relevantMaps.Contains(map) || TerminatingOrDeleted(uid) || !light.Enabled ||
                    light.Radius <= 0f || light.Energy <= 0f ||
                    MetaData(uid).EntityPrototype?.ID == ProxyPrototype || !SupportsMask(light) || IsOccluded(uid, xform))
                    continue;
                var position = _transform.GetWorldPosition(uid) + _transform.GetWorldRotation(uid).RotateVec(light.Offset);
                if (!_sources.TryGetValue(map, out var entries))
                    _sources.Add(map, entries = new());
                entries.Add((uid, light, position));
            }
        }

        foreach (var (upper, lower, position) in _openings)
        {
            Accumulate(upper, lower, position);
            Accumulate(lower, upper, position);
        }

        foreach (var (key, rgb) in _contributions)
            UpdateProxy(key, rgb);

        var stale = new List<(MapId Map, Vector2 Position)>();
        foreach (var (key, uid) in _proxies)
        {
            if (_active.Contains(key) && !TerminatingOrDeleted(uid))
                continue;
            if (!TerminatingOrDeleted(uid))
                QueueDel(uid);
            stale.Add(key);
        }
        foreach (var key in stale)
        {
            _proxies.Remove(key);
            _lastRgb.Remove(key);
        }
    }

    private void CollectOpenings()
    {
        _openings.Clear();
        var rifts = EntityQueryEnumerator<SWZRiftAtmosphereComponent, MapGridComponent, TransformComponent>();
        while (rifts.MoveNext(out var grid, out var rift, out var gridComp, out var transform))
        {
            foreach (var cell in rift.Cells)
            {
                if (_openings.Count >= MaxOpenings)
                    return;
                if (!_maps.GetTileRef((grid, gridComp), cell).Tile.IsEmpty)
                    continue;
                var upper = _maps.GridTileToWorld(grid, gridComp, cell);
                if (!_layers.TryOffsetLayer(upper, -1, out var lower) || !_shafts.TryGetCell(lower, out _, out _))
                    continue;
                _openings.Add((transform.MapID, lower.MapId, upper.Position));
            }
        }

        var shafts = EntityQueryEnumerator<SWZShaftEndComponent, TransformComponent>();
        while (shafts.MoveNext(out var uid, out var end, out var xform))
        {
            if (_openings.Count >= MaxOpenings)
                return;
            if (end.Direction != -1 || !xform.Anchored || TerminatingOrDeleted(uid))
                continue;
            var upper = _transform.GetMapCoordinates(uid);
            if (!_shafts.TryGetCell(upper, out var grid, out var cell) ||
                _maps.GetTileRef(grid, cell).Tile.TypeId != _tiles[SWZExcavationSystem.OpenTile].TileId ||
                !_layers.TryOffsetLayer(upper, -1, out var lower) ||
                !_shafts.TryGetCell(lower, out var lowerGrid, out var lowerCell) ||
                _shafts.FindEnd(lowerGrid, lowerCell, 1) == null)
                continue;
            _openings.Add((upper.MapId, lower.MapId, upper.Position));
        }
    }

    private void Accumulate(MapId target, MapId source, Vector2 position)
    {
        var rgb = Vector3.Zero;
        if (_sources.TryGetValue(source, out var sources))
        {
            foreach (var (uid, light, at) in sources)
            {
                var distance = Vector2.Distance(position, at);
                if (distance >= light.Radius ||
                    !_interaction.InRangeUnobstructed(new MapCoordinates(at, source), new MapCoordinates(position, source),
                        light.Radius, CollisionGroup.Opaque, entity => entity == uid))
                    continue;
                var mask = MaskFactor(uid, light, position - at);
                var s = Math.Clamp(MathF.Sqrt(distance * distance + 1f) / light.Radius, 0f, 1f);
                var s2 = s * s;
                var curve = s + (s2 - s) * Math.Clamp(light.CurveFactor, 0f, 1f);
                var attenuation = Math.Clamp((1f - s2) * (1f - s2) / (1f + light.Falloff * curve), 0f, 1f);
                var intensity = light.Energy * Transmission * mask * attenuation;
                rgb += new Vector3(light.Color.R, light.Color.G, light.Color.B) * intensity;
            }
        }

        var key = (target, position);
        _contributions.TryGetValue(key, out var previous);
        _contributions[key] = previous + rgb;
    }

    private void UpdateProxy((MapId Map, Vector2 Position) key, Vector3 rgb)
    {
        // Limit aggregate brightness, then quantize to avoid needless network updates.
        var peak = MathF.Max(rgb.X, MathF.Max(rgb.Y, rgb.Z));
        if (peak > MaxEnergy)
            rgb *= MaxEnergy / peak;
        rgb = new Vector3(MathF.Round(rgb.X * 32f), MathF.Round(rgb.Y * 32f), MathF.Round(rgb.Z * 32f)) / 32f;
        var quantizedPeak = MathF.Max(rgb.X, MathF.Max(rgb.Y, rgb.Z));
        var energy = MathF.Min(MaxEnergy, quantizedPeak);
        if (energy < 1f / 32f)
            return;
        _active.Add(key);
        if (!_proxies.TryGetValue(key, out var proxy) || TerminatingOrDeleted(proxy))
        {
            proxy = Spawn(ProxyPrototype, _transform.ToCoordinates(new MapCoordinates(key.Position, key.Map)));
            _proxies[key] = proxy;
            _lastRgb.Remove(key);
        }
        if (_lastRgb.TryGetValue(key, out var previous) && previous == rgb)
            return;
        _lastRgb[key] = rgb;
        _lights.SetColor(proxy, new Color(rgb.X / quantizedPeak, rgb.Y / quantizedPeak, rgb.Z / quantizedPeak, 1f));
        _lights.SetEnergy(proxy, energy);
        _lights.SetRadius(proxy, ProxyRadius);
    }

    internal IEnumerable<(EntityUid Entity, Vector2 Position)> ProxiesOn(MapId map)
    {
        foreach (var (key, uid) in _proxies)
            if (key.Map == map && !TerminatingOrDeleted(uid))
                yield return (uid, key.Position);
    }

    // Unknown masks are not projected. The standard cone is approximated by a soft angular cutoff.
    private static bool SupportsMask(PointLightComponent light) =>
        string.IsNullOrEmpty(light.MaskPath) || light.MaskPath == "/Textures/Effects/LightMasks/cone.png";

    private float MaskFactor(EntityUid uid, PointLightComponent light, Vector2 delta)
    {
        if (string.IsNullOrEmpty(light.MaskPath) || delta.LengthSquared() < 0.0001f)
            return 1f;
        var rotation = light.Rotation;
        var forward = rotation.RotateVec(Vector2.UnitY);
        if (light.MaskAutoRotate)
            forward = _transform.GetWorldRotation(uid).RotateVec(forward);
        var dot = Vector2.Dot(Vector2.Normalize(delta), forward);
        return Math.Clamp((dot - 0.8f) / 0.1f, 0f, 1f);
    }

    private bool IsOccluded(EntityUid uid, TransformComponent transform)
    {
        foreach (var container in _containers.GetContainingContainers((uid, transform)))
            if (container.OccludesLight)
                return true;
        return false;
    }
}

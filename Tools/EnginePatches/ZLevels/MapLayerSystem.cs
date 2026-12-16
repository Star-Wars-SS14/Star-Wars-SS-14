using System.Collections.Generic;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using static Robust.Shared.GameObjects.SharedMapSystem;

namespace Robust.Shared.GameObjects;

/// <summary>
/// Runtime topology for vertically aligned 2D maps. A map outside a stack is a
/// standalone level zero. Registration does not create maps, move entities, or
/// change visibility or physics. Stack members must use the same XY frame.
/// </summary>
public sealed class MapLayerSystem : EntitySystem
{
    [Dependency] private readonly SharedMapSystem _maps = default!;

    private readonly Dictionary<MapId, (MapId Root, int Level)> _members = new();
    private readonly Dictionary<MapId, Dictionary<int, MapId>> _stacks = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MapRemovedEvent>(OnMapRemoved);
    }

    public void OnSaveCommand(MapStackSaveCommandEvent request) => RaiseLocalEvent(request);

    public bool IsStacked(MapId map) =>
        _members.TryGetValue(map, out var member) && _stacks[member.Root].Count > 1;

    /// <summary>
    /// Attaches an existing map at a nonzero level of a zero-level root.
    /// Rejects missing maps, duplicate levels, and membership in two stacks.
    /// </summary>
    public bool TryAddLayer(MapId root, int level, MapId member)
    {
        if (level == 0 || root == member ||
            !_maps.MapExists(root) || !_maps.MapExists(member) ||
            _members.ContainsKey(member))
            return false;

        if (_members.TryGetValue(root, out var rootMembership) && rootMembership.Root != root)
            return false;

        if (!_stacks.TryGetValue(root, out var layers))
        {
            layers = new Dictionary<int, MapId> { [0] = root };
            _stacks.Add(root, layers);
            _members.Add(root, (root, 0));
        }

        if (!layers.TryAdd(level, member))
            return false;

        _members.Add(member, (root, level));
        return true;
    }

    /// <summary>Returns the stack root and discrete level for a live map.</summary>
    public bool TryGetLayer(MapId map, out MapId root, out int level)
    {
        root = MapId.Nullspace;
        level = 0;
        if (!_maps.MapExists(map))
            return false;

        if (_members.TryGetValue(map, out var membership))
            (root, level) = membership;
        else
            root = map;

        return true;
    }

    /// <summary>
    /// Resolves the map at a relative level, preserving the source XY position.
    /// Success says nothing about floor, clearance or whether traversal is allowed.
    /// </summary>
    public bool TryOffsetLayer(MapCoordinates source, int offset, out MapCoordinates destination)
    {
        destination = MapCoordinates.Nullspace;

        if (!TryGetLayer(source.MapId, out var root, out var level))
            return false;

        if (offset == 0)
        {
            destination = source;
            return true;
        }

        var targetLevel = (long) level + offset;
        if (targetLevel < int.MinValue || targetLevel > int.MaxValue ||
            !_stacks.TryGetValue(root, out var layers) ||
            !layers.TryGetValue((int) targetLevel, out var targetMap))
            return false;

        destination = new MapCoordinates(source.Position, targetMap);
        return true;
    }

    private void OnMapRemoved(MapRemovedEvent ev)
    {
        if (!_members.Remove(ev.MapId, out var membership))
            return;

        if (ev.MapId == membership.Root)
        {
            if (_stacks.Remove(membership.Root, out var stack))
            {
                foreach (var member in stack.Values)
                    _members.Remove(member);
            }

            return;
        }

        _stacks[membership.Root].Remove(membership.Level);
    }
}

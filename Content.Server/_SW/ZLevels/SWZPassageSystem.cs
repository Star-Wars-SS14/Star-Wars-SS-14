using System.Collections.Generic;
using System.Numerics;
using Content.Shared._SW.ZLevels;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.StepTrigger.Systems;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.Server._SW.ZLevels;

/// <summary>Pairs permanent ladders and stairs by their world endpoints on adjacent maps.</summary>
public sealed class SWZPassageSystem : EntitySystem
{
    [Dependency] private readonly MapLayerSystem _layers = default!;
    [Dependency] private readonly SharedMapSystem _maps = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SWZShaftSystem _shafts = default!;
    [Dependency] private readonly MobStateSystem _mobs = default!;

    private readonly Dictionary<EntityUid, EntityUid> _arrivedOn = new();
    private readonly List<(EntityUid User, EntityUid Entry)> _pendingSteps = new();

    public override void Initialize()
    {
        UpdatesAfter.Add(typeof(StepTriggerSystem));
        SubscribeLocalEvent<SWZPassageEndComponent, InteractHandEvent>(OnHand);
        SubscribeLocalEvent<SWZPassageEndComponent, StepTriggerAttemptEvent>(OnStepAttempt);
        SubscribeLocalEvent<SWZPassageEndComponent, StepTriggeredOffEvent>(OnStep);
    }

    private void OnHand(Entity<SWZPassageEndComponent> entry, ref InteractHandEvent args)
    {
        if (!args.Handled && TryTraverse(args.User, entry))
            args.Handled = true;
    }

    private void OnStepAttempt(Entity<SWZPassageEndComponent> entry, ref StepTriggerAttemptEvent args)
    {
        if (entry.Comp.Kind == SWZPassageKind.Stairs && _mobs.IsAlive(args.Tripper) &&
            _arrivedOn.GetValueOrDefault(args.Tripper) != entry.Owner)
            args.Continue = true;
    }

    private void OnStep(Entity<SWZPassageEndComponent> entry, ref StepTriggeredOffEvent args)
    {
        if (entry.Comp.Kind == SWZPassageKind.Stairs)
            _pendingSteps.Add((args.Tripper, entry.Owner));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        // Do not move players while StepTriggerSystem is iterating its collision lists.
        // An arrival pad only triggers again after the player has stepped away.
        foreach (var (user, entry) in _arrivedOn)
        {
            if (TerminatingOrDeleted(user) || TerminatingOrDeleted(entry) ||
                !_transform.GetMapCoordinates(user).InRange(_transform.GetMapCoordinates(entry), 0.8f))
                _arrivedOn.Remove(user);
        }

        foreach (var (user, entry) in _pendingSteps)
        {
            if (!TerminatingOrDeleted(user) && !TerminatingOrDeleted(entry) &&
                TryComp<SWZPassageEndComponent>(entry, out var passage) &&
                _transform.GetMapCoordinates(user).InRange(_transform.GetMapCoordinates(entry), 0.65f))
                TryTraverse(user, (entry, passage));
        }
        _pendingSteps.Clear();
    }

    public bool TryTraverse(EntityUid user, Entity<SWZPassageEndComponent> entry)
    {
        var component = entry.Comp;
        if (component.Direction is not (-1 or 1) || !_mobs.IsAlive(user) ||
            !_shafts.CanTraverse(user, entry.Owner) || !Transform(entry.Owner).Anchored ||
            _arrivedOn.GetValueOrDefault(user) == entry.Owner)
            return false;

        var source = _transform.GetMapCoordinates(entry.Owner);
        if (!_layers.TryOffsetLayer(source, component.Direction, out var lower))
            return false;

        var at = new MapCoordinates(lower.Position + WorldOffset(entry.Owner, component), lower.MapId);
        if (!_shafts.TryGetCell(source, out _, out _) || !_shafts.TryGetCell(at, out var grid, out var tile))
            return false;

        var entries = _maps.GetAnchoredEntitiesEnumerator(grid.Owner, grid.Comp, tile);
        EntityUid? peer = null;
        MapCoordinates destination = default;
        while (entries.MoveNext(out var possible))
        {
            if (TerminatingOrDeleted(possible.Value) ||
                !TryComp<SWZPassageEndComponent>(possible.Value, out var matching) ||
                matching.Kind != component.Kind || matching.Direction != -component.Direction)
                continue;

            var position = _transform.GetMapCoordinates(possible.Value);
            if (Vector2.DistanceSquared(position.Position, at.Position) > 0.01f ||
                Vector2.DistanceSquared(position.Position + WorldOffset(possible.Value, matching), source.Position) > 0.01f)
                continue;

            if (peer != null)
                return false; // Ambiguous pairs are a mapping mistake, not a random destination.

            peer = possible.Value;
            destination = position;
        }

        if (peer is not { } opposite || _shafts.IsBlocked(destination, opposite))
            return false;

        if (component.Kind == SWZPassageKind.Stairs)
            _arrivedOn[user] = opposite;
        _shafts.MoveAcross(user, destination);
        return true;
    }

    private Vector2 WorldOffset(EntityUid uid, SWZPassageEndComponent component) =>
        _transform.GetWorldRotation(uid).RotateVec(component.Offset);
}

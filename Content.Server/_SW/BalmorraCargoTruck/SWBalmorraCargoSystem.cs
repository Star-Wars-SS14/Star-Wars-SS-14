using System.Linq;
using System.Numerics;
using Content.Shared._SW.Vehicle;
using Content.Shared.ActionBlocker;
using Content.Shared.DragDrop;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Destructible;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Storage.Components;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._SW.BalmorraCargoTruck;

public sealed partial class SWBalmorraCargoSystem : EntitySystem
{
    private const string CargoContainer = "sw-balmorra-cargo";
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private DamageableSystem _damageable = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWBalmorraCargoComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<SWBalmorraCargoComponent, DamageChangedEvent>(OnDamageChanged);
        SubscribeLocalEvent<SWBalmorraCargoComponent, DestructionEventArgs>(OnDestruction);
        SubscribeLocalEvent<SWBalmorraCargoComponent, DragDropTargetEvent>(OnDrop);
        SubscribeLocalEvent<SWBalmorraCargoComponent, GetVerbsEvent<AlternativeVerb>>(OnVerbs);
        SubscribeLocalEvent<SWBalmorraCargoComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<SWBalmorraCargoComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<SWBalmorraCargoComponent, EntityTerminatingEvent>(OnTerminating);
    }

    private void OnDamageChanged(Entity<SWBalmorraCargoComponent> ent, ref DamageChangedEvent args)
    {
        if (!TryComp<SWVehicleDamageVisualsComponent>(ent, out var visuals) || !visuals.Damaged ||
            !TryComp<DamageableComponent>(ent, out var damageable) ||
            _damageable.GetTotalDamage((ent.Owner, damageable)) >= visuals.DamagedThreshold)
            return;

        visuals.Damaged = false;
        _appearance.SetData(ent, SWVehicleDamageVisuals.Damaged, false);
        Dirty(ent.Owner, visuals);
    }

    private void OnDestruction(Entity<SWBalmorraCargoComponent> ent, ref DestructionEventArgs args)
    {
        if (ent.Comp.WreckSpawned || ent.Comp.Wreck is not { } wreckProto)
            return;

        ent.Comp.WreckSpawned = true;
        var rotation = _transform.GetWorldRotation(ent);
        var wreck = Spawn(wreckProto, Transform(ent).Coordinates);
        _transform.SetWorldRotation(wreck, rotation);
    }
    private void OnInit(Entity<SWBalmorraCargoComponent> ent, ref ComponentInit args)
    {
        _containers.EnsureContainer<Container>(ent, CargoContainer);
        UpdateVisuals(ent);
    }

    private bool Stationary(EntityUid uid) => TryComp<PhysicsComponent>(uid, out var body) &&
        body.LinearVelocity.LengthSquared() < 0.01f && Math.Abs(body.AngularVelocity) < 0.1f;

    private bool ValidCrate(EntityUid crate)
    {
        var proto = MetaData(crate).EntityPrototype;
        return proto != null && _prototypes.EnumerateAllParents<EntityPrototype>(proto.ID, true).Any(p => p.id == "BaseCrate") &&
            TryComp<EntityStorageComponent>(crate, out var storage) && !storage.Open && !Transform(crate).Anchored &&
            !_containers.TryGetContainingContainer(crate, out _);
    }

    private bool ContainsMob(EntityUid entity, HashSet<EntityUid> visited)
    {
        if (!visited.Add(entity) || TryComp<MobStateComponent>(entity, out var mob) && !_mobs.IsDead(entity, mob))
            return true;
        if (!TryComp<ContainerManagerComponent>(entity, out var manager))
            return false;
        foreach (var container in manager.Containers.Values)
        foreach (var child in container.ContainedEntities)
            if (ContainsMob(child, visited))
                return true;
        return false;
    }

    private void OnDrop(Entity<SWBalmorraCargoComponent> ent, ref DragDropTargetEvent args)
    {
        if (args.Handled || !Stationary(ent) || !ValidCrate(args.Dragged))
            return;
        if (!_blocker.CanInteract(args.User, ent) || !_blocker.CanInteract(args.User, args.Dragged) ||
            !_interaction.IsAccessible(args.User, args.Dragged) || !_interaction.InRangeUnobstructed(args.User, ent.Owner) ||
            !_interaction.InRangeUnobstructed(args.User, args.Dragged))
            return;
        if (!_containers.TryGetContainer(ent, CargoContainer, out var container) || container.ContainedEntities.Count >= 2)
            return;
        if (ContainsMob(args.Dragged, new HashSet<EntityUid>()))
        {
            _popup.PopupEntity(Loc.GetString("sw-balmorra-truck-living-cargo"), ent, args.User);
            args.Handled = true;
            return;
        }
        args.Handled = _containers.Insert(args.Dragged, container);
    }

    private void OnVerbs(Entity<SWBalmorraCargoComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !_containers.TryGetContainer(ent, CargoContainer, out var container))
            return;
        var user = args.User;
        var index = 0;
        foreach (var crate in container.ContainedEntities.ToArray())
        {
            index++;
            var cargo = crate;
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString("sw-balmorra-truck-unload", ("number", index), ("crate", Name(cargo))),
                // The cargo may be outside the client's visibility; use a fixed icon while retaining its identity.
                Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/eject.svg.192dpi.png")),
                IconEntity = GetNetEntity(cargo),
                Act = () => Unload(ent, user, cargo),
            });
        }
    }

    private void Unload(Entity<SWBalmorraCargoComponent> ent, EntityUid user, EntityUid crate)
    {
        if (TerminatingOrDeleted(ent) || TerminatingOrDeleted(crate) || !Stationary(ent))
            return;
        if (!_blocker.CanInteract(user, ent) || !_interaction.IsAccessible(user, ent.Owner) || !_interaction.InRangeUnobstructed(user, ent.Owner))
            return;
        if (!_containers.TryGetContainer(ent, CargoContainer, out var container) || !container.Contains(crate))
            return;
        if (Transform(ent).GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridData))
            return;

        var offsets = new[] { new Vector2(-1.6f, -1), new Vector2(-1.6f, 1), new Vector2(1.6f, -1), new Vector2(1.6f, 1),
            new Vector2(-2, 0), new Vector2(2, 0), new Vector2(0, -2.5f), new Vector2(0, 2.5f),
            new Vector2(-2, -1.5f), new Vector2(2, -1.5f), new Vector2(-2, 1.5f), new Vector2(2, 1.5f) };
        foreach (var offset in offsets)
        {
            var destination = _transform.ToMapCoordinates(new EntityCoordinates(ent, offset));
            var coords = _transform.ToCoordinates(grid, destination);
            if (!_interaction.InRangeUnobstructed(user, coords))
                continue;
            // No-rotation crates align with their new grid parent; other crates preserve their world rotation.
            var rotation = Transform(crate).NoLocalRotation
                ? _transform.GetWorldRotation(grid)
                : _transform.GetWorldRotation(crate);
            var bounds = _lookup.GetAABBNoContainer(crate, destination.Position, rotation);
            var tiles = _maps.GetTilesIntersecting(grid, gridData, bounds, ignoreEmpty: false).ToArray();
            if (tiles.Length == 0 || tiles.Any(t => t.Tile.IsEmpty))
                continue;
            var occupied = _lookup.GetEntitiesIntersecting(destination.MapId, bounds, LookupFlags.Static | LookupFlags.Dynamic | LookupFlags.Sundries)
                .Any(other => other != grid && other != ent.Owner && other != crate &&
                    TryComp<PhysicsComponent>(other, out var physics) && physics.CanCollide &&
                    _lookup.GetAABBNoContainer(other, _transform.GetWorldPosition(other), _transform.GetWorldRotation(other)).Intersects(bounds));
            if (occupied)
                continue;
            _containers.Remove(crate, container, destination: coords);
            return;
        }
        _popup.PopupEntity(Loc.GetString("sw-balmorra-truck-no-space"), ent, user);
    }

    private void OnInserted(Entity<SWBalmorraCargoComponent> ent, ref EntInsertedIntoContainerMessage args) => UpdateVisuals(ent);
    private void OnRemoved(Entity<SWBalmorraCargoComponent> ent, ref EntRemovedFromContainerMessage args) => UpdateVisuals(ent);

    private void UpdateVisuals(Entity<SWBalmorraCargoComponent> ent)
    {
        if (!_containers.TryGetContainer(ent, CargoContainer, out var container))
            return;
        _appearance.SetData(ent, SWBalmorraCargoVisuals.First, container.ContainedEntities.Count >= 1);
        _appearance.SetData(ent, SWBalmorraCargoVisuals.Second, container.ContainedEntities.Count >= 2);
    }

    private void OnTerminating(Entity<SWBalmorraCargoComponent> ent, ref EntityTerminatingEvent args)
    {
        if (!_containers.TryGetContainer(ent, CargoContainer, out var container))
            return;
        foreach (var crate in container.ContainedEntities.ToArray())
            _containers.Remove(crate, container, force: true);
    }
}

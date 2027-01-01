using System.Linq;
using Content.Shared.DragDrop;
using Content.Shared.Storage.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameStates;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._SW.Vehicle;

[RegisterComponent, NetworkedComponent]
public sealed partial class SWBalmorraCargoComponent : Component
{
    [DataField] public EntProtoId? Wreck;
    [DataField] public bool WreckSpawned;
}

[Serializable, NetSerializable]
public enum SWBalmorraCargoVisuals : byte
{
    First,
    Second,
}

public sealed partial class SWBalmorraCargoDragSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedContainerSystem _containers = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<EntityStorageComponent, CanDragEvent>(OnCanDrag);
        SubscribeLocalEvent<SWBalmorraCargoComponent, CanDropTargetEvent>(OnCanDrop);
    }

    private bool IsCrate(EntityUid uid)
    {
        var proto = MetaData(uid).EntityPrototype;
        return proto != null && _prototypes.EnumerateAllParents<EntityPrototype>(proto.ID, true).Any(p => p.id == "BaseCrate");
    }

    private void OnCanDrag(Entity<EntityStorageComponent> ent, ref CanDragEvent args)
    {
        if (IsCrate(ent) && !ent.Comp.Open && !Transform(ent).Anchored)
            args.Handled = true;
    }

    private void OnCanDrop(Entity<SWBalmorraCargoComponent> ent, ref CanDropTargetEvent args)
    {
        args.Handled = true;
        args.CanDrop = IsCrate(args.Dragged) && TryComp<EntityStorageComponent>(args.Dragged, out var storage) &&
            !storage.Open && !Transform(args.Dragged).Anchored &&
            TryComp<PhysicsComponent>(ent, out var body) && body.LinearVelocity.LengthSquared() < 0.01f &&
            Math.Abs(body.AngularVelocity) < 0.1f &&
            _containers.TryGetContainer(ent, "sw-balmorra-cargo", out var cargo) && cargo.ContainedEntities.Count < 2;
    }
}

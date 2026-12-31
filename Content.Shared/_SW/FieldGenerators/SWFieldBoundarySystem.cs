using System.Numerics;
using Content.Shared.Physics;
using Content.Shared.Projectiles;
using Content.Shared.Trigger;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Reflect;
using Robust.Shared.GameStates;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Shared._SW.FieldGenerators;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SWFieldBoundaryComponent : Component
{
    [AutoNetworkedField] public EntityUid Generator;
    public readonly Dictionary<EntityUid, TimeSpan> Contacts = new();
    public TimeSpan NextPrune;
    public float? FixtureRadius;
    public bool FixtureParticle;
}

/// <summary>Prediction and server use the same collision filtering; charge is server-only.</summary>
public sealed partial class SWFieldBoundarySystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private FixtureSystem _fixtures = default!;
    [Dependency] private MetaDataSystem _metadata = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const int SegmentCount = 64;
    private static readonly string[] FixtureIds = CreateFixtureIds();
    private readonly Vector2[] _points = new Vector2[4];

    private static string[] CreateFixtureIds()
    {
        var ids = new string[SegmentCount];
        for (var i = 0; i < ids.Length; i++)
            ids[i] = $"field-{i}";
        return ids;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<SWFieldBoundaryComponent>();
        while (query.MoveNext(out var uid, out var boundary))
        {
            if (!TryComp<SWFieldGeneratorComponent>(boundary.Generator, out var generator) ||
                !generator.Active || generator.Boundary != uid)
                continue;

            Refresh(uid, boundary, generator, _timing.CurTime - _metadata.GetPauseTime(boundary.Generator));
        }
    }

    public void Refresh(EntityUid uid, SWFieldBoundaryComponent boundary, SWFieldGeneratorComponent generator, TimeSpan now)
    {
        if (!TryComp<PhysicsComponent>(uid, out var physics) ||
            !TryComp<FixturesComponent>(uid, out var manager))
            return;

        var radius = generator.PhysicsRadiusAt(now);
        if (boundary.FixtureRadius == radius && boundary.FixtureParticle == generator.Particle &&
            manager.FixtureCount == SegmentCount)
            return;

        boundary.FixtureRadius = null;
        for (var i = 0; i < SegmentCount; i++)
            _fixtures.DestroyFixture(uid, FixtureIds[i], updates: false, body: physics, manager: manager);

        var layer = generator.Particle
            ? CollisionGroup.Impassable | CollisionGroup.HighImpassable | CollisionGroup.MidImpassable | CollisionGroup.LowImpassable | CollisionGroup.BulletImpassable
            : CollisionGroup.BulletImpassable;
        var inner = radius - 0.5f;
        var outer = radius + 0.5f;
        for (var i = 0; i < SegmentCount; i++)
        {
            var a = MathF.Tau * i / SegmentCount;
            var b = MathF.Tau * (i + 1) / SegmentCount;
            var first = new Vector2(MathF.Cos(a), MathF.Sin(a));
            var second = new Vector2(MathF.Cos(b), MathF.Sin(b));
            _points[0] = first * inner;
            _points[1] = first * outer;
            _points[2] = second * outer;
            _points[3] = second * inner;
            var shape = new PolygonShape();
            if (!shape.Set(_points, _points.Length))
                throw new InvalidOperationException("Failed to create field segment");
            if (!_fixtures.TryCreateFixture(uid, shape, FixtureIds[i], collisionLayer: (int) layer,
                    manager: manager, body: physics, updates: i == SegmentCount - 1))
                return;
        }

        boundary.FixtureRadius = radius;
        boundary.FixtureParticle = generator.Particle;
        _physics.WakeBody(uid, body: physics);
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWFieldBoundaryComponent, PreventCollideEvent>(OnPreventCollide);
        SubscribeLocalEvent<SWFieldEnergyProjectileComponent, AttemptTriggerEvent>(OnEnergyTrigger);
    }

    private void OnEnergyTrigger(Entity<SWFieldEnergyProjectileComponent> ent, ref AttemptTriggerEvent args)
    {
        if (args.User is { } target && HasComp<SWFieldBoundaryComponent>(target))
            args.Cancelled = true;
    }
    private void OnPreventCollide(Entity<SWFieldBoundaryComponent> ent, ref PreventCollideEvent args)
    {
        if (!TryComp<SWFieldGeneratorComponent>(ent.Comp.Generator, out var generator) || !generator.Active || generator.Boundary != ent.Owner)
        {
            args.Cancelled = true;
            return;
        }

        var energy = HasComp<SWFieldEnergyProjectileComponent>(args.OtherEntity) ||
                     (HasComp<ProjectileComponent>(args.OtherEntity) &&
                      TryComp<ReflectiveComponent>(args.OtherEntity, out var reflective) &&
                      (reflective.Reflective & ReflectType.Energy) != 0);
        if (generator.Particle)
        {
            if (energy)
                args.Cancelled = true;
            return;
        }

        if (!energy)
        {
            args.Cancelled = true;
            return;
        }

        var radial = _transform.GetWorldPosition(args.OtherEntity) - _transform.GetWorldPosition(ent.Comp.Generator);
        var velocity = _physics.GetMapLinearVelocity(args.OtherEntity, args.OtherBody)
                     - _physics.GetMapLinearVelocity(ent.Comp.Generator);
        if (Vector2.Dot(radial, velocity) >= 0)
            args.Cancelled = true;
    }
}

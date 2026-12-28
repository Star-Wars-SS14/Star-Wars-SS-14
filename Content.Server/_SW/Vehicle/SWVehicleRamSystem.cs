using System.Numerics;
using Content.Server.Destructible;
using Content.Server._SW.GlobalWar;
using Content.Server._SW.GlobalWar.Politics;
using Content.Shared._SW.Vehicle;
using Content.Shared.Camera;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Throwing;
using Robust.Server.Player;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._SW.Vehicle;

public sealed partial class SWVehicleRamSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private DestructibleSystem _destructible = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedCameraRecoilSystem _camera = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SWGlobalWarCampaignSystem _campaign = default!;
    [Dependency] private SWGlobalWarPlanetSystem _planets = default!;

    private readonly List<(EntityUid Vehicle, EntityUid Target, Vector2 Direction, EntityUid? Driver)> _pending = new();
    private readonly List<(EntityUid Vehicle, EntityUid Target, Vector2 Direction, EntityUid? Driver)> _collisions = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWVehicleRamComponent, StartCollideEvent>(OnCollide);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _pending.Clear();
        _pending.AddRange(_collisions);
        _collisions.Clear();
        var query = EntityQueryEnumerator<SWVehicleRamComponent, PhysicsComponent, InputMoverComponent>();
        while (query.MoveNext(out var uid, out var ram, out var body, out var mover))
        {
            var forward = _transform.GetWorldRotation(Transform(uid)).RotateVec(-Vector2.UnitY);
            var speed = Vector2.Dot(body.LinearVelocity, forward);
            var throttle = 0;
            if (mover.CanMove)
            {
                if ((mover.HeldMoveButtons & MoveButtons.Up) != 0)
                    throttle++;
                if ((mover.HeldMoveButtons & MoveButtons.Down) != 0)
                    throttle--;
            }

            var contacts = _physics.GetContacts(uid);
            while (contacts.MoveNext(out var contact))
            {
                if (!contact.IsTouching || !contact.Enabled || !contact.Hard)
                    continue;
                var other = contact.EntityA == uid ? contact.EntityB : contact.EntityA;
                if (!HasComp<SWVehicleRamTargetComponent>(other))
                    continue;

                contact.GetWorldManifold(_physics.GetPhysicsTransform(contact.EntityA),
                    _physics.GetPhysicsTransform(contact.EntityB), out var normal);
                if (contact.EntityB == uid)
                    normal = -normal;
                var toward = Vector2.Dot(forward, normal);
                if (MathF.Abs(toward) < 0.01f)
                    continue;

                var movingIntoContact = speed * toward >= ram.MinimumSpeed;
                var startingIntoContact = MathF.Abs(speed) < ram.MinimumSpeed &&
                                          speed * toward >= -0.01f &&
                                          throttle * toward > 0.01f;
                if (!movingIntoContact && !startingIntoContact)
                    continue;

                _pending.Add((uid, other, forward * MathF.Sign(toward), GetDriver(uid)));
            }
        }

        // Damage can delete fixtures and mutate the contact collections.
        foreach (var (uid, other, direction, driver) in _pending)
        {
            if (!TryComp<SWVehicleRamComponent>(uid, out var ram) ||
                !TryComp<SWVehicleRamTargetComponent>(other, out var target) ||
                TerminatingOrDeleted(other) || EntityManager.IsQueuedForDeletion(other))
                continue;
            // In a campaign a driverless vehicle cannot bypass the hostility check.
            // Revalidate the captured driver so exit or replacement cannot change attribution.
            if (_campaign.TryGetCampaign(out _) && _planets.TryGetPhysicalLocation(other, out _, out _) &&
                (driver == null || GetDriver(uid) != driver))
                continue;
            Ram((uid, ram), other, target, direction, driver);
        }
    }

    private void OnCollide(Entity<SWVehicleRamComponent> ent, ref StartCollideEvent args)
    {
        if (!args.OurFixture.Hard || !args.OtherFixture.Hard)
            return;

        var forward = _transform.GetWorldRotation(Transform(ent)).RotateVec(-Vector2.UnitY);
        var velocity = args.OurBody.LinearVelocity;
        var normal = args.WorldNormal;
        var offset = _transform.GetWorldPosition(args.OtherEntity) - _transform.GetWorldPosition(ent);
        if (Vector2.Dot(normal, offset) < 0)
            normal = -normal;
        var toward = Vector2.Dot(forward, normal);
        if (Vector2.Dot(velocity, forward) * toward < ent.Comp.MinimumSpeed)
            return;

        // Preserve the pre-solve impact until Update; never destroy fixtures during contact enumeration.
        if (HasComp<SWVehicleRamTargetComponent>(args.OtherEntity))
        {
            _collisions.Add((ent.Owner, args.OtherEntity, forward * MathF.Sign(toward), GetDriver(ent.Owner)));
            return;
        }

        if (!HasComp<SWAntiTankObstacleComponent>(args.OtherEntity) ||
            _timing.CurTime < ent.Comp.NextImpact)
            return;

        ent.Comp.NextImpact = _timing.CurTime + ent.Comp.ImpactCooldown;
        Impact(ent, args.OtherEntity, velocity);
    }

    private EntityUid? GetDriver(EntityUid vehicle)
    {
        if (!TryComp<SWVehicleComponent>(vehicle, out var component))
            return null;

        foreach (var (role, info) in component.RolesInfo)
        {
            if (info.Occupant is not { } netOccupant ||
                !TryGetEntity(netOccupant, out var occupant) ||
                TerminatingOrDeleted(occupant.Value) ||
                !HasComp<SWRedirectMovementComponent>(occupant.Value) ||
                !TryComp<SWInVehicleComponent>(occupant.Value, out var inVehicle) ||
                inVehicle.Vehicle != vehicle || inVehicle.OccupiedRole != role)
                continue;
            return occupant.Value;
        }

        return null;
    }

    private void Ram(Entity<SWVehicleRamComponent> ent, EntityUid other, SWVehicleRamTargetComponent target, Vector2 direction, EntityUid? driver)
    {
        if (!TryComp<DamageableComponent>(other, out var damageable))
            return;

        var threshold = _destructible.DestroyedAt(other);
        if (threshold == FixedPoint2.MaxValue)
            return;
        var remaining = threshold - _damage.GetTotalDamage((other, damageable));
        if (remaining <= FixedPoint2.Zero)
            return;

        var coords = Transform(other).Coordinates;
        // The ordinary threshold preserves the structure's normal drops.
        if (!_damage.TryChangeDamage((other, damageable), ent.Comp.Damage * remaining,
                ignoreResistances: true, origin: driver ?? ent.Owner, ignoreGlobalModifiers: true))
            return;

        if (target.Debris is { } debris)
        {
            for (var i = 0; i < target.DebrisCount; i++)
            {
                var fragment = Spawn(debris, coords);
                _throwing.TryThrow(fragment, _random.NextVector2(), 3f, recoil: false, playSound: false);
            }
        }

        Impact(ent, other, direction);
    }

    private void Impact(Entity<SWVehicleRamComponent> ent, EntityUid obstacle, Vector2 velocity)
    {
        _audio.PlayPvs(ent.Comp.ImpactSound, obstacle);
        var epicenter = _transform.GetMapCoordinates(obstacle);
        var players = Filter.Empty();
        players.AddInRange(epicenter, ent.Comp.ShakeRange, _players, EntityManager);
        var direction = velocity.Normalized();
        foreach (var player in players.Recipients)
        {
            if (player.AttachedEntity is not { } uid)
                continue;
            var distance = (_transform.GetWorldPosition(uid) - epicenter.Position).Length();
            var strength = ent.Comp.ShakeStrength * MathF.Max(0, 1 - distance / ent.Comp.ShakeRange);
            _camera.KickCamera(uid, direction * strength);
        }
    }
}

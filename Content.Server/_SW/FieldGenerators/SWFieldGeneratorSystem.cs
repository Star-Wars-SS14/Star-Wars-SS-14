using System.Numerics;
using System.Linq;
using Content.Shared._SW.FieldGenerators;
using Content.Server.Administration.Managers;
using Content.Shared.Administration;
using Content.Shared.ActionBlocker;
using Content.Shared.Examine;
using Content.Shared.Ghost.Components;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Physics;
using Content.Shared.Projectiles;
using Content.Shared.Throwing;
using Content.Shared.UserInterface;
using Robust.Server.Audio;
using Robust.Server.GameStates;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._SW.FieldGenerators;

public sealed class SWFieldGeneratorSystem : EntitySystem
{
    [Dependency] private FixtureSystem _fixtures = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private PvsOverrideSystem _pvs = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private IAdminManager _admins = default!;
    private TimeSpan _nextUiRefresh;

    private readonly HashSet<EntityUid> _rayFields = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWFieldGeneratorComponent, ActivatableUIOpenAttemptEvent>(OnOpenAttempt);
        SubscribeLocalEvent<SWFieldGeneratorComponent, BoundUIOpenedEvent>(OnUiOpened);
        SubscribeLocalEvent<SWFieldGeneratorComponent, SWFieldGeneratorPowerMessage>(OnPowerMessage);
        SubscribeLocalEvent<SWFieldGeneratorComponent, SWFieldGeneratorRadiusMessage>(OnRadiusMessage);
        SubscribeLocalEvent<SWFieldGeneratorComponent, ExaminedEvent>(OnExamine);
        SubscribeLocalEvent<SWFieldGeneratorComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<SWFieldBoundaryComponent, StartCollideEvent>(OnContact);
        SubscribeLocalEvent<SWFieldBoundaryComponent, ComponentShutdown>(OnBoundaryShutdown);
        SubscribeLocalEvent<SWFieldBoundaryComponent, ProjectileReflectAttemptEvent>(OnProjectile);
    }

    private bool CanUse(EntityUid generator, EntityUid user)
    {
        if (TerminatingOrDeleted(generator) || TerminatingOrDeleted(user) ||
            !Transform(generator).Anchored || Transform(generator).GridUid == null)
            return false;

        if (TryComp<GhostComponent>(user, out var ghost))
        {
            // Follow the standard same-map remote UI privileges of a real, attached admin ghost.
            return ghost.CanGhostInteract &&
                   HasComp<IgnoreUIRangeComponent>(user) &&
                   HasComp<BypassInteractionChecksComponent>(user) &&
                   TryComp<ActorComponent>(user, out var actor) &&
                   actor.PlayerSession.AttachedEntity == user &&
                   _admins.HasAdminFlag(actor.PlayerSession, AdminFlags.Admin) &&
                   Transform(user).MapID == Transform(generator).MapID &&
                   _blocker.CanInteract(user, generator) &&
                   _blocker.CanComplexInteract(user);
        }

        return _mobs.IsAlive(user) && !_mobs.IsIncapacitated(user) &&
               _blocker.CanInteract(user, generator) &&
               _interaction.IsAccessible(user, generator) &&
               _interaction.InRangeUnobstructed(user, generator, range: 2.5f);
    }

    private void OnOpenAttempt(Entity<SWFieldGeneratorComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (!CanUse(ent, args.User))
            args.Cancel();
    }

    private void OnUiOpened(Entity<SWFieldGeneratorComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (!Equals(args.UiKey, SWFieldGeneratorUiKey.Key))
            return;
        if (!CanUse(ent, args.Actor))
        {
            _ui.CloseUi(ent.Owner, SWFieldGeneratorUiKey.Key, args.Actor);
            return;
        }
        UpdateUi(ent);
    }

    private bool CanControl(Entity<SWFieldGeneratorComponent> ent, EntityUid user) =>
        _ui.IsUiOpen(ent.Owner, SWFieldGeneratorUiKey.Key, user) && CanUse(ent, user);

    private void OnPowerMessage(Entity<SWFieldGeneratorComponent> ent, ref SWFieldGeneratorPowerMessage args)
    {
        if (!CanControl(ent, args.Actor) || ent.Comp.Enabled == args.Enabled)
            return;
        ent.Comp.Enabled = args.Enabled;
        SetActive(ent, ent.Comp.Enabled && !ent.Comp.Depleted && ent.Comp.Charge > 0);
        UpdateUi(ent);
    }

    private void OnRadiusMessage(Entity<SWFieldGeneratorComponent> ent, ref SWFieldGeneratorRadiusMessage args)
    {
        if (!CanControl(ent, args.Actor) || args.Radius is < 5 or > 50 || args.Radius == ent.Comp.Radius)
            return;
        ent.Comp.Radius = args.Radius;
        Dirty(ent);
        if (ent.Comp.Active)
        {
            SetActive(ent, false);
            SetActiveInternal(ent, true, false);
        }
        UpdateUi(ent);
    }

    private void UpdateUi(Entity<SWFieldGeneratorComponent> ent)
    {
        _ui.SetUiState(ent.Owner, SWFieldGeneratorUiKey.Key,
            new SWFieldGeneratorUiState(ent.Comp.Particle, ent.Comp.Enabled, ent.Comp.Active,
                ent.Comp.Depleted, ent.Comp.Radius, (int) ent.Comp.Charge));
    }
    private void OnExamine(Entity<SWFieldGeneratorComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("sw-field-examine",
            ("charge", (int) ent.Comp.Charge), ("radius", ent.Comp.Radius)));
    }

    private void OnShutdown(Entity<SWFieldGeneratorComponent> ent, ref ComponentShutdown args)
    {
        ent.Comp.Enabled = false;
        SetActive(ent, false);
        if (ent.Comp.PvsActive)
            _pvs.RemoveGlobalOverride(ent);
        ent.Comp.PvsActive = false;
        ent.Comp.HideAt = null;
    }

    private void SetActive(Entity<SWFieldGeneratorComponent> ent, bool active) => SetActiveInternal(ent, active, true);

    private void SetActiveInternal(Entity<SWFieldGeneratorComponent> ent, bool active, bool playRestore)
    {
        if (ent.Comp.Active == active)
        {
            if (!active && ent.Comp.PvsActive)
                ent.Comp.HideAt = ent.Comp.Enabled ? null : _timing.CurTime + TimeSpan.FromSeconds(1.5);
            return;
        }

        if (active && (Transform(ent).GridUid == null || !Transform(ent).Anchored))
            return;

        ent.Comp.Active = active;
        Dirty(ent);
        if (!active)
        {
            _rayFields.Remove(ent.Owner);
            if (ent.Comp.Boundary is { } boundary)
                QueueDel(boundary);
            ent.Comp.Boundary = null;
            Dirty(ent);
            ent.Comp.HideAt = ent.Comp.Enabled ? null : _timing.CurTime + TimeSpan.FromSeconds(1.5);
            return;
        }

        var uid = Spawn(null, new EntityCoordinates(ent, Vector2.Zero));
        ent.Comp.Boundary = uid;
        Dirty(ent);
        var physics = AddComp<PhysicsComponent>(uid);
        EnsureComp<FixturesComponent>(uid);
        _physics.SetBodyType(uid, BodyType.Static, body: physics);
        var boundaryComp = AddComp<SWFieldBoundaryComponent>(uid);
        boundaryComp.Generator = ent.Owner;
        Dirty(uid, boundaryComp);
        var layer = ent.Comp.Particle
            ? CollisionGroup.Impassable | CollisionGroup.HighImpassable | CollisionGroup.MidImpassable | CollisionGroup.LowImpassable | CollisionGroup.BulletImpassable
            : CollisionGroup.BulletImpassable;
        // Independent convex fixtures avoid duplicate child contacts for one fixture pair.
        // One tile of radial thickness covers a 55 tiles/s projectile at the default
        // 60 physics substeps per second, including at the seam.
        var count = Math.Max(16, ent.Comp.Radius * 4);
        for (var i = 0; i < count; i++)
        {
            var a = MathF.Tau * i / count;
            var b = MathF.Tau * (i + 1) / count;
            var first = new Vector2(MathF.Cos(a), MathF.Sin(a));
            var second = new Vector2(MathF.Cos(b), MathF.Sin(b));
            var inner = ent.Comp.Radius - 0.5f;
            var outer = ent.Comp.Radius + 0.5f;
            var points = new[] { first * inner, first * outer, second * outer, second * inner };
            var shape = new PolygonShape();
            if (!shape.Set(points, points.Length))
                throw new InvalidOperationException("Failed to create field segment");
            _fixtures.TryCreateFixture(uid, shape, $"field-{i}", collisionLayer: (int) layer,
                body: physics, updates: i == count - 1);
        }
        _physics.WakeBody(uid, body: physics);
        ent.Comp.HideAt = null;
        if (!ent.Comp.PvsActive)
        {
            _pvs.AddGlobalOverride(ent);
            ent.Comp.PvsActive = true;
        }
        if (!ent.Comp.Particle)
            _rayFields.Add(ent.Owner);
        if (playRestore)
            Play(ent, Vector2.Zero, "restore");
    }

    private void OnBoundaryShutdown(Entity<SWFieldBoundaryComponent> ent, ref ComponentShutdown args)
    {
        if (!TryComp<SWFieldGeneratorComponent>(ent.Comp.Generator, out var generator) ||
            generator.Boundary != ent.Owner)
            return;

        generator.Boundary = null;
        generator.Enabled = false;
        SetActive((ent.Comp.Generator, generator), false);
    }

    private void OnProjectile(Entity<SWFieldBoundaryComponent> ent, ref ProjectileReflectAttemptEvent args)
    {
        if (!TryComp<SWFieldGeneratorComponent>(ent.Comp.Generator, out var generator) || !generator.Active || generator.Boundary != ent.Owner)
            return;

        args.Cancelled = true;
        PruneContacts(ent.Comp);
        if (ent.Comp.Contacts.TryGetValue(args.ProjUid, out var previous) && previous == _timing.CurTime)
            return;
        ent.Comp.Contacts[args.ProjUid] = _timing.CurTime;
        var point = _transform.GetWorldPosition(args.ProjUid);
        Impact((ent.Comp.Generator, generator), point, generator.Particle ? 40 : 25, false);
        if (args.Component.DeleteOnCollide)
        {
            QueueDel(args.ProjUid);
        }
        else
        {
            // Recoverable projectiles (e.g. arrows) must remain available for pickup.
            if (args.Component.OnlyCollideWhenShot)
                args.Component.Weapon = null;
            else
                args.Component.ProjectileSpent = true;
            Dirty(args.ProjUid, args.Component);
            _physics.SetLinearVelocity(args.ProjUid, Vector2.Zero);
        }
    }

    private void OnContact(Entity<SWFieldBoundaryComponent> ent, ref StartCollideEvent args)
    {
        if (!TryComp<SWFieldGeneratorComponent>(ent.Comp.Generator, out var generator) || !generator.Active ||
            generator.Boundary != ent.Owner || !generator.Particle ||
            (TryComp<ProjectileComponent>(args.OtherEntity, out var projectile) &&
             (!HasComp<ThrownItemComponent>(args.OtherEntity) || !projectile.OnlyCollideWhenShot || projectile.Weapon != null)) ||
            args.OtherBody.BodyType == BodyType.Static)
            return;

        PruneContacts(ent.Comp);
        if (ent.Comp.Contacts.TryGetValue(args.OtherEntity, out var last) && _timing.CurTime - last < TimeSpan.FromSeconds(1))
            return;
        ent.Comp.Contacts[args.OtherEntity] = _timing.CurTime;
        var point = args.PointCount > 0 ? args.WorldPoints[0] : _transform.GetWorldPosition(args.OtherEntity);
        Impact((ent.Comp.Generator, generator), point, 10, false);
    }

    private void PruneContacts(SWFieldBoundaryComponent boundary)
    {
        if (_timing.CurTime < boundary.NextPrune)
            return;
        boundary.NextPrune = _timing.CurTime + TimeSpan.FromSeconds(5);
        foreach (var (uid, time) in boundary.Contacts.ToArray())
        {
            if (_timing.CurTime - time >= TimeSpan.FromSeconds(1))
                boundary.Contacts.Remove(uid);
        }
    }
    private void Impact(Entity<SWFieldGeneratorComponent> ent, Vector2 worldPosition, float cost, bool heavy)
    {
        var local = (-_transform.GetWorldRotation(ent)).RotateVec(worldPosition - _transform.GetWorldPosition(ent));
        var coords = new EntityCoordinates(ent, local);
        var map = _transform.ToMapCoordinates(coords);
        var filter = Filter.Pvs(map).AddInRange(map, 24f);
        RaiseNetworkEvent(new SWFieldImpactEvent(GetNetEntity(ent), local, heavy), filter);
        Play(ent, local, heavy ? "heavy" : "hit");
        ent.Comp.LastHit = _timing.CurTime;
        ent.Comp.Charge = Math.Max(0, ent.Comp.Charge - cost * (ent.Comp.Radius + 5) / 20f);
        Dirty(ent);
        if (ent.Comp.Charge <= 0)
        {
            ent.Comp.Depleted = true;
            SetActive(ent, false);
            Play(ent, Vector2.Zero, "collapse");
        }
    }

    private void Play(Entity<SWFieldGeneratorComponent> ent, Vector2 position, string name)
    {
        var coords = new EntityCoordinates(ent, position);
        var map = _transform.ToMapCoordinates(coords);
        var range = name is "restore" or "collapse" ? ent.Comp.Radius + 16f : 24f;
        var parameters = AudioParams.Default.WithMaxDistance(range)
            .WithReferenceDistance(name is "restore" or "collapse" ? ent.Comp.Radius : 4f);
        _audio.PlayStatic(new SoundPathSpecifier("/Audio/_SW/FieldGenerators/" + name + ".ogg"),
            Filter.Pvs(map).AddInRange(map, range), coords, true, parameters);
    }

    public bool TryAbsorbOrbital(EntityCoordinates point)
    {
        var map = _transform.ToMapCoordinates(point);
        foreach (var uid in _rayFields)
        {
            if (!TryComp<SWFieldGeneratorComponent>(uid, out var field) || !field.Active)
                continue;
            var center = _transform.ToMapCoordinates(Transform(uid).Coordinates);
            if (center.MapId != map.MapId || Vector2.DistanceSquared(center.Position, map.Position) > field.Radius * field.Radius)
                continue;
            Impact((uid, field), map.Position, 250, true);
            return true;
        }
        return false;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var refreshUi = _timing.CurTime >= _nextUiRefresh;
        if (refreshUi)
            _nextUiRefresh = _timing.CurTime + TimeSpan.FromSeconds(0.25);
        var query = EntityQueryEnumerator<SWFieldGeneratorComponent>();
        while (query.MoveNext(out var uid, out var field))
        {
            if (refreshUi && _ui.IsUiOpen(uid, SWFieldGeneratorUiKey.Key))
            {
                foreach (var actor in _ui.GetActors(uid, SWFieldGeneratorUiKey.Key).ToArray())
                {
                    if (!CanUse(uid, actor))
                        _ui.CloseUi(uid, SWFieldGeneratorUiKey.Key, actor);
                }
                if (_ui.IsUiOpen(uid, SWFieldGeneratorUiKey.Key))
                    UpdateUi((uid, field));
            }
            if (field.HideAt is { } hideAt && _timing.CurTime >= hideAt)
            {
                if (field.PvsActive)
                    _pvs.RemoveGlobalOverride(uid);
                field.PvsActive = false;
                field.HideAt = null;
            }
            if (field.Active && (Transform(uid).GridUid == null || !Transform(uid).Anchored))
            {
                field.Enabled = false;
                SetActive((uid, field), false);
            }
            if (field.Charge >= 1000 || _timing.CurTime - field.LastHit < TimeSpan.FromSeconds(5))
                continue;
            field.Charge = Math.Min(1000, field.Charge + 50 * frameTime);
            Dirty(uid, field);
            if (field.Depleted && field.Charge >= 500)
            {
                field.Depleted = false;
                if (field.Enabled)
                    SetActive((uid, field), true);
            }
        }
    }
}

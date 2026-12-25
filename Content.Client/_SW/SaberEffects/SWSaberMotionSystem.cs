using System.Numerics;
using Content.Shared._SW.SaberEffects;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Toggleable;
using Content.Shared.Weapons.Melee;
using Robust.Client.Graphics;
using Robust.Client.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._SW.SaberEffects;

public sealed partial class SWSaberMotionSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    private SWSaberTrailOverlay _overlay = default!;
    private SWSaberBackTrailOverlay _backOverlay = default!;
    private readonly Dictionary<EntityUid, SWSaberFlightTrail> _flights = new();

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new SWSaberTrailOverlay(EntityManager, _timing);
        _overlays.AddOverlay(_overlay);
        _backOverlay = new SWSaberBackTrailOverlay(_overlay);
        _overlays.AddOverlay(_backOverlay);
        SubscribeLocalEvent<SWSaberFlightComponent, ComponentStartup>(OnFlightStart);
        SubscribeLocalEvent<SWSaberFlightComponent, ComponentShutdown>(OnFlightEnd);
        InitializeHeld();
        UpdatesOutsidePrediction = true;
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay(_backOverlay);
        _overlays.RemoveOverlay(_overlay);
        _flights.Clear();
        _held.Clear();
        base.Shutdown();
    }

    private void OnFlightStart(Entity<SWSaberFlightComponent> ent, ref ComponentStartup args)
    {
        if (_flights.Count >= 64 || !HasComp<SWSaberMotionComponent>(ent))
            return;
        foreach (var old in _overlay.Flights)
            if (old.Entity == ent.Owner)
                old.CatchConsumed = true;
        var trail = new SWSaberFlightTrail(ent.Owner);
        _flights[ent.Owner] = trail;
        _overlay.Flights.Add(trail);
    }

    private void OnFlightEnd(Entity<SWSaberFlightComponent> ent, ref ComponentShutdown args)
    {
        if (_flights.Remove(ent.Owner, out var trail))
        {
            trail.Returning |= ent.Comp.Returning;
            trail.Ended = _timing.RealTime;
            TryCatchReturnedSaber(ent.Owner, trail);
        }
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var now = _timing.RealTime;
        foreach (var (uid, trail) in _flights)
        {
            if (!TryComp(uid, out TransformComponent? xform) || xform.MapID == MapId.Nullspace ||
                !TryComp(uid, out ItemToggleComponent? toggle) || !toggle.Activated ||
                !TryComp(uid, out SWSaberMotionComponent? motion) ||
                !_appearance.TryGetData<Color>(uid, ToggleableVisuals.Color, out var color))
            {
                trail.Clear();
                continue;
            }
            var (position, rotation) = _transform.GetWorldPositionRotation(xform);
            if (trail.Map != xform.MapID)
                trail.Clear();
            trail.Map = xform.MapID;
            trail.Color = color;
            trail.Length = motion.BladeLength;
            trail.DoubleBlade = motion.DoubleBlade;
            trail.Returning = TryComp(uid, out SWSaberFlightComponent? flight) && flight.Returning;
            if (TryComp(uid, out SpriteComponent? sprite))
                rotation += sprite.Rotation;
            var grip = position + rotation.RotateVec(motion.GripPivot);
            trail.Sample(grip, rotation + Vector2.One.ToWorldAngle(), now);
        }
        UpdateHeld(now);
        _overlay.Prune(now);
    }

    /// <summary>Called after the stock body lunge; returns true when the stock arc is replaced.</summary>
    public bool TrySwing(EntityUid user, EntityUid weapon, Angle angle, Vector2 localPos, string? animation)
    {
        if (!_held.TryGetValue(weapon, out var held) || held.User != user ||
            !TryResolveLayers(weapon, held, out _, out _, out var xform, out _, out _) ||
            !TryComp(weapon, out MeleeWeaponComponent? melee) ||
            !_appearance.TryGetData<Color>(weapon, ToggleableVisuals.Color, out _))
            return false;
        var parentRotation = _transform.GetWorldRotation(xform.ParentUid);
        var heavy = animation == melee.WideAnimation.ToString();
        held.Player.Attack(parentRotation + localPos.ToWorldAngle(), heavy, _timing.RealTime);
        return true;
    }
}

internal sealed class SWSaberFlightTrail(EntityUid entity)
{
    public readonly EntityUid Entity = entity;
    public readonly Vector2[] Positions = new Vector2[24];
    public readonly Angle[] Rotations = new Angle[24];
    public readonly TimeSpan[] Times = new TimeSpan[24];
    public int Count;
    public MapId Map;
    public Color Color;
    public float Length;
    public bool DoubleBlade;
    public bool Returning;
    public bool CatchConsumed;
    public TimeSpan? Ended;
    public void Clear() => Count = 0;
    public void Sample(Vector2 pos, Angle rot, TimeSpan now)
    {
        if (Count > 0 && (now - Times[Count - 1]).TotalSeconds < 0.025)
            return;
        if (Count > 0 && Vector2.DistanceSquared(pos, Positions[Count - 1]) > 9f)
            Clear();
        if (Count == Positions.Length)
        {
            Array.Copy(Positions, 1, Positions, 0, Count - 1);
            Array.Copy(Rotations, 1, Rotations, 0, Count - 1);
            Array.Copy(Times, 1, Times, 0, Count - 1);
            Count--;
        }
        Positions[Count] = pos;
        Rotations[Count] = rot;
        Times[Count++] = now;
    }
}

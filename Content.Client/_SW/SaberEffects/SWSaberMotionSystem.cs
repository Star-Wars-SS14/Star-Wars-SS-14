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
    internal static readonly TimeSpan CatchTimeout = TimeSpan.FromSeconds(1);
    private readonly Dictionary<(EntityUid Weapon, uint FlightId), (EntityUid User, TimeSpan Received)> _pendingCatches = new();
    private readonly List<(EntityUid Weapon, uint FlightId)> _expiredCatches = new();

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new SWSaberTrailOverlay(EntityManager, _timing);
        _overlays.AddOverlay(_overlay);
        _backOverlay = new SWSaberBackTrailOverlay(_overlay);
        _overlays.AddOverlay(_backOverlay);
        SubscribeNetworkEvent<SWSaberCaughtEvent>(OnCaught);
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
        _pendingCatches.Clear();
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
        var trail = new SWSaberFlightTrail(ent.Owner) { FlightId = ent.Comp.FlightId };
        _flights[ent.Owner] = trail;
        _overlay.Flights.Add(trail);
    }

    private void OnFlightEnd(Entity<SWSaberFlightComponent> ent, ref ComponentShutdown args)
    {
        if (_flights.Remove(ent.Owner, out var trail))
        {
            trail.Returning |= ent.Comp.Returning;
            if (ent.Comp.FlightId != 0) trail.FlightId = ent.Comp.FlightId;
            trail.Ended = _timing.RealTime;
            TryCatchReturnedSabers(_timing.RealTime);
        }
    }

    private void OnCaught(SWSaberCaughtEvent ev)
    {
        if (ev.FlightId == 0 || !TryGetEntity(ev.Weapon, out var weapon) || weapon == null ||
            !TryGetEntity(ev.User, out var user) || user == null || _pendingCatches.Count >= 64)
            return;
        var key = (weapon.Value, ev.FlightId);
        if (!_pendingCatches.ContainsKey(key))
            _pendingCatches.Add(key, (user.Value, _timing.RealTime));
        TryCatchReturnedSabers(_timing.RealTime);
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
            trail.DoubleBlade = motion.DoubleBlade;
            if (TryComp(uid, out SWSaberFlightComponent? flight))
            {
                trail.Returning = flight.Returning;
                if (flight.FlightId != 0) trail.FlightId = flight.FlightId;
            }
            var scale = Vector2.One;
            if (TryComp(uid, out SpriteComponent? sprite))
            {
                rotation += sprite.Rotation;
                scale = sprite.Scale;
            }
            var grip = position + rotation.RotateVec(motion.GripPivot * scale);
            var length = motion.BladeLength * (Vector2.Normalize(Vector2.One) * scale).Length();
            trail.Sample(grip, rotation + (Vector2.One * scale).ToWorldAngle(), length, now);
        }
        UpdateHeld(now);
        TryCatchReturnedSabers(now);
        _expiredCatches.Clear();
        foreach (var (key, pending) in _pendingCatches)
            if (now - pending.Received > CatchTimeout) _expiredCatches.Add(key);
        foreach (var key in _expiredCatches) _pendingCatches.Remove(key);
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
    public readonly float[] Lengths = new float[24];
    public uint FlightId;
    public int Count;
    public MapId Map;
    public Color Color;
    public bool DoubleBlade;
    public bool Returning;
    public bool CatchConsumed;
    public bool WasHeldAfterFlight;
    public TimeSpan? Ended;
    public void Clear() => Count = 0;
    public void Sample(Vector2 pos, Angle rot, float length, TimeSpan now)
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
            Array.Copy(Lengths, 1, Lengths, 0, Count - 1);
            Count--;
        }
        Positions[Count] = pos;
        Rotations[Count] = rot;
        Lengths[Count] = length;
        Times[Count++] = now;
    }
}

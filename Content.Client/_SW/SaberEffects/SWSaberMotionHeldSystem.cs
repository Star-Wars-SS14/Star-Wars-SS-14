using System.Numerics;
using Content.Shared._SW.ForceAbilities;
using Content.Shared._SW.SaberEffects;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Stealth.Components;
using Content.Shared.Toggleable;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Utility;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Map;
using Robust.Shared.Serialization.TypeSerializers.Implementations;

namespace Content.Client._SW.SaberEffects;

public sealed partial class SWSaberMotionSystem
{
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    private readonly Dictionary<EntityUid, HeldSaber> _held = new();
    private readonly List<EntityUid> _expiredHeld = new();

    private sealed class HeldSaber(EntityUid user, string hilt, string blade, HandLocation location, string handId)
    {
        public readonly EntityUid User = user;
        public readonly string Hilt = hilt;
        public readonly string Blade = blade;
        public readonly HandLocation Location = location;
        public readonly string HandId = handId;
        public readonly SWSaberPosePlayer Player = new();
        public bool Behind;
    }

    private void InitializeHeld()
    {
        // ContainerSystem updates owner visibility in FrameUpdate.
        UpdatesAfter.Add(typeof(ContainerSystem));
        SubscribeLocalEvent<SWSaberMotionComponent, HeldVisualsUpdatedEvent>(OnSaberHeldUpdated);
        SubscribeLocalEvent<SWSaberMotionComponent, GotEquippedHandEvent>(OnSaberEquipped);
        SubscribeLocalEvent<SWSaberMotionComponent, GotUnequippedHandEvent>(OnSaberUnequipped);
    }

    private void OnSaberEquipped(EntityUid uid, SWSaberMotionComponent motion, GotEquippedHandEvent args)
    {
        foreach (var flight in _overlay.Flights)
            if (flight.Entity == uid)
                flight.WasHeldAfterFlight = true;
    }

    private void OnSaberUnequipped(EntityUid uid, SWSaberMotionComponent motion, GotUnequippedHandEvent args)
    {
        foreach (var flight in _overlay.Flights)
        {
            if (flight.Entity != uid || (flight.Ended == null && !flight.WasHeldAfterFlight))
                continue;
            flight.CatchConsumed = true;
            _pendingCatches.Remove((uid, flight.FlightId));
        }
    }

    internal bool TryApplyHeldSaberVisuals(EntityUid uid, GetInhandVisualsEvent args)
    {
        if (!HasComp<SWSaberMotionComponent>(uid) ||
            !TryComp(uid, out ItemToggleComponent? toggle) || !toggle.Activated ||
            !TryComp(uid, out SpriteComponent? source) || source.LayerData.Count < 2)
            return false;
        var name = args.Location.ToString().ToLowerInvariant();
        var hilt = args.Layers.FindIndex(x => x.Item1 == $"inhand-{name}" || x.Item1 == $"wielded-inhand-{name}");
        var blade = args.Layers.FindIndex(x => x.Item1 == $"inhand-{name}-toggle");
        if (hilt < 0 || blade < 0 || source.LayerData[0].ActualRsi == null || source.LayerData[1].ActualRsi == null)
            return false;
        var hiltKey = args.Layers[hilt].Item1;
        var bladeKey = args.Layers[blade].Item1;
        args.Layers[hilt] = (hiltKey, WorldLayer(source.LayerData[0], false));
        args.Layers[blade] = (bladeKey, WorldLayer(source.LayerData[1], true));
        return true;
    }

    private static PrototypeLayerData WorldLayer(SpriteComponent.Layer layer, bool blade)
    {
        return new PrototypeLayerData
        {
            RsiPath = layer.ActualRsi!.Path.ToString(),
            State = layer.State.Name,
            Color = layer.Color,
            Shader = blade ? "unshaded" : null,
        };
    }

    private void OnSaberHeldUpdated(EntityUid uid, SWSaberMotionComponent motion, HeldVisualsUpdatedEvent args)
    {
        if (!TryComp(uid, out ItemToggleComponent? toggle) || !toggle.Activated ||
            !TryComp(args.User, out HandsComponent? hands) ||
            !_hands.IsHolding((args.User, hands), uid, out var handId) ||
            !_hands.TryGetHand((args.User, hands), handId, out var hand))
        {
            _held.Remove(uid);
            _overlay.ClearHeld(uid);
            return;
        }
        var name = hand.Value.Location.ToString().ToLowerInvariant();
        var hilt = $"inhand-{name}";
        if (!args.RevealedLayers.Contains(hilt)) hilt = $"wielded-{hilt}";
        var blade = $"inhand-{name}-toggle";
        if (!args.RevealedLayers.Contains(hilt) || !args.RevealedLayers.Contains(blade))
        {
            _held.Remove(uid);
            _overlay.ClearHeld(uid);
            return;
        }
        if (!_held.TryGetValue(uid, out var previous) || previous.User != args.User || previous.Hilt != hilt || previous.Blade != blade || previous.HandId != handId)
            _held[uid] = new HeldSaber(args.User, hilt, blade, hand.Value.Location, handId);
        else
            previous.Behind = false; // HandsSystem recreated the layers at the front.
        TryCatchReturnedSabers(_timing.RealTime);
    }

    private void TryCatchReturnedSabers(TimeSpan now)
    {
        foreach (var flight in _overlay.Flights)
        {
            if (flight.CatchConsumed || flight.FlightId == 0 || flight.Ended == null || flight.Count == 0 ||
                !_pendingCatches.TryGetValue((flight.Entity, flight.FlightId), out var pending) ||
                now - pending.Received > CatchTimeout || now - flight.Ended.Value > CatchTimeout ||
                !_held.TryGetValue(flight.Entity, out var held) || held.User != pending.User ||
                !TryResolveLayers(flight.Entity, held, out _, out _, out _, out _, out _))
                continue;
            flight.CatchConsumed = true;
            _pendingCatches.Remove((flight.Entity, flight.FlightId));
            held.Player.Catch(flight.Rotations[flight.Count - 1], now);
        }
    }

    public void Impact(EntityUid weapon, Angle toward, bool parried)
    {
        if (_held.TryGetValue(weapon, out var held))
            held.Player.Impact(toward, parried, _timing.RealTime);
    }

    private bool IsStillInSameHand(EntityUid weapon, HeldSaber held)
    {
        return TryComp(held.User, out HandsComponent? hands) &&
               _hands.IsHolding((held.User, hands), weapon, out var handId) && handId == held.HandId &&
               _hands.TryGetHand((held.User, hands), handId, out var hand) && hand.Value.Location == held.Location;
    }

    private bool TryResolveLayers(EntityUid weapon, HeldSaber held, out SWSaberMotionComponent motion,
        out SpriteComponent sprite, out TransformComponent xform, out SpriteComponent.Layer hilt,
        out SpriteComponent.Layer blade)
    {
        motion = default!;
        sprite = default!;
        xform = default!;
        hilt = default!;
        blade = default!;
        if (!TryComp(weapon, out ItemToggleComponent? toggle) || !toggle.Activated ||
            !TryComp(weapon, out SWSaberMotionComponent? foundMotion) ||
            !IsStillInSameHand(weapon, held) ||
            !TryComp(held.User, out SpriteComponent? foundSprite) ||
            !TryComp(weapon, out SpriteComponent? source) || source.LayerData.Count < 2 ||
            !TryComp(held.User, out TransformComponent? foundXform) || foundXform.MapID == MapId.Nullspace ||
            !_sprites.TryGetLayer((held.User, foundSprite), held.Hilt, out var foundHilt, false) ||
            !_sprites.TryGetLayer((held.User, foundSprite), held.Blade, out var foundBlade, false) ||
            foundHilt.ActualRsi != source.LayerData[0].ActualRsi || foundHilt.State != source.LayerData[0].State ||
            foundBlade.ActualRsi != source.LayerData[1].ActualRsi || foundBlade.State != source.LayerData[1].State)
            return false;
        motion = foundMotion;
        sprite = foundSprite;
        xform = foundXform;
        hilt = foundHilt;
        blade = foundBlade;
        return true;
    }

    private void UpdateHeld(TimeSpan now)
    {
        _expiredHeld.Clear();
        foreach (var (weapon, held) in _held)
        {
            if (!TryResolveLayers(weapon, held, out var motion, out var sprite, out var xform, out var hilt, out var blade))
            {
                _expiredHeld.Add(weapon);
                _overlay.ClearHeld(weapon);
                continue;
            }
            if (!_appearance.TryGetData<Color>(weapon, ToggleableVisuals.Color, out var color))
            {
                _overlay.ClearHeld(weapon);
                continue;
            }
            var facing = _transform.GetWorldRotation(xform);
            var screenAngle = (facing + _eye.CurrentEye.Rotation).Reduced().FlipPositive();
            var screenFacing = sprite.EnableDirectionOverride
                ? sprite.DirectionOverride.Convert(RsiDirectionType.Dir4).Convert()
                : SpriteComponent.Layer.GetDirection(RsiDirectionType.Dir4, screenAngle).Convert();
            var behind = screenFacing switch
            {
                Direction.North => true,
                Direction.East => held.Location == HandLocation.Left,
                Direction.West => held.Location == HandLocation.Right,
                _ => false,
            };
            if (behind != held.Behind)
            {
                MoveHeldLayers(held, sprite, hilt, blade, behind);
                held.Behind = behind;
            }
            var blocking = _appearance.TryGetData<bool>(weapon, SWWeaponBlockVisuals.Blocking, out var active) && active;
            var form = TryComp(held.User, out SWSaberFormComponent? selected) ? selected.Form : SWSaberForm.Duel;
            var pose = held.Player.Sample(facing, held.Location == HandLocation.Left, blocking, motion.DoubleBlade, form, now);
            var baseRotation = sprite.NoRotation ? -_eye.CurrentEye.Rotation : facing;
            if (!sprite.NoRotation && sprite.SnapCardinals)
                baseRotation -= screenAngle.RoundToCardinalAngle();

            var handAnchor = GetHandAnchor(screenFacing, held.Location);
            if (!TryCalculateHeldTransform(sprite.LocalMatrix, baseRotation, ref pose, handAnchor, motion.GripPivot,
                    out var rotation, out var offset, out var lengthScale))
            {
                _overlay.ClearHeld(weapon);
                continue;
            }
            _sprites.LayerSetRotation(hilt, rotation);
            _sprites.LayerSetRotation(blade, rotation);
            _sprites.LayerSetOffset(hilt, offset);
            _sprites.LayerSetOffset(blade, offset);
            _sprites.LayerSetColor(blade, color);
            if (sprite.Visible && !sprite.ContainerOccluded &&
                (!TryComp(held.User, out StealthComponent? stealth) || !stealth.Enabled))
            {
                var center = _transform.GetWorldPosition(xform) + baseRotation.RotateVec(sprite.Offset);
                _overlay.SampleHeld(weapon, xform.MapID, center, pose, motion.BladeLength * lengthScale, motion.DoubleBlade, color, now, behind);
            }
            else
                _overlay.ClearHeld(weapon);
        }
        foreach (var weapon in _expiredHeld)
            _held.Remove(weapon);
    }

    // Centers of the human hand sprites in 32 px frames, including the
    // visible strip of the hand behind the body in side views.
    private static Vector2 GetHandAnchor(Direction facing, HandLocation hand)
    {
        var left = hand == HandLocation.Left;
        var x = facing switch
        {
            Direction.South => left ? 6f : -7f,
            Direction.North => left ? -7f : 6f,
            Direction.East => left ? 4.5f : -2f,
            Direction.West => left ? 2f : -4.5f,
            _ => 0f,
        };
        return new Vector2(x, -3.5f) / 32f;
    }

    internal static bool TryCalculateHeldTransform(Matrix3x2 local, Angle baseRotation, ref SWSaberPose pose,
        Vector2 handAnchor, Vector2 pivot, out Angle rotation, out Vector2 offset, out float lengthScale)
    {
        var matrix = local * Matrix3x2.CreateRotation((float) baseRotation.Theta);
        if (!Matrix3x2.Invert(matrix, out var inverse))
        {
            rotation = default;
            offset = default;
            lengthScale = 0f;
            return false;
        }
        // Bound the gesture in local pixels even when the character is scaled.
        var gesture = Vector2.TransformNormal(pose.Grip, inverse);
        var distance = gesture.Length();
        const float maxGesture = 1.5f / 32f;
        if (distance > 0f)
            gesture *= maxGesture * MathF.Tanh(distance / maxGesture) / distance;
        var localGrip = handAnchor + gesture;
        pose = pose with { Grip = Vector2.TransformNormal(localGrip, matrix) };
        var localDirection = Vector2.TransformNormal(pose.Blade.ToWorldVec(), inverse);
        rotation = localDirection.ToWorldAngle() - Vector2.One.ToWorldAngle();
        offset = localGrip - rotation.RotateVec(pivot);
        lengthScale = Vector2.TransformNormal(rotation.RotateVec(Vector2.Normalize(Vector2.One)), matrix).Length();
        return true;
    }

    private void MoveHeldLayers(HeldSaber held, SpriteComponent sprite, SpriteComponent.Layer hilt,
        SpriteComponent.Layer blade, bool behind)
    {
        var entity = (held.User, sprite);
        var hiltMaskKey = $"{held.Hilt}-displacement";
        var bladeMaskKey = $"{held.Blade}-displacement";
        _sprites.TryGetLayer(entity, hiltMaskKey, out var hiltMask, false);
        _sprites.TryGetLayer(entity, bladeMaskKey, out var bladeMask, false);

        // The displacement layer must render immediately before its target layer.
        var layers = new (string Key, SpriteComponent.Layer? Layer)[]
        {
            (hiltMaskKey, hiltMask), (held.Hilt, hilt),
            (bladeMaskKey, bladeMask), (held.Blade, blade),
        };
        foreach (var (key, layer) in layers)
            if (layer != null)
                _sprites.RemoveLayer(entity, key);

        if (behind)
        {
            for (var i = layers.Length - 1; i >= 0; i--)
            {
                var (key, layer) = layers[i];
                if (layer != null)
                    _sprites.LayerMapSet(entity, key, _sprites.AddLayer(entity, layer, 0));
            }
        }
        else
        {
            foreach (var (key, layer) in layers)
                if (layer != null)
                    _sprites.LayerMapSet(entity, key, _sprites.AddLayer(entity, layer));
        }
    }
}

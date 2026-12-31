using System.Numerics;
using Content.Shared._SW.ForceAbilities;
using Content.Shared._SW.ForceAbilities.SWMeleeWeaponSystem;
using Robust.Shared.Map;

namespace Content.Client.Weapons.Melee;

public sealed partial class MeleeWeaponSystem
{
    [Dependency] private SharedAppearanceSystem _swAppearance = default!;

    private TimeSpan _lastReflectAimSent;
    private Vector2 _lastReflectAim;
    private EntityUid? _lastReflectWeapon;

    private Vector2 GetSWReflectAim(EntityUid user, MapCoordinates mouse)
    {
        var origin = TransformSystem.GetMapCoordinates(user);
        return mouse.MapId != MapId.Nullspace && mouse.MapId == origin.MapId
            ? mouse.Position - origin.Position
            : Vector2.Zero;
    }

    private void UpdateSWReflectAim(EntityUid user, EntityUid weapon)
    {
        if (!TryComp<SWWeaponBlockComponent>(weapon, out var block) || block.DirectedReflectSpread == null ||
            !_swAppearance.TryGetData<bool>(weapon, SWWeaponBlockVisuals.Blocking, out var blocking) || !blocking)
        {
            _lastReflectWeapon = null;
            return;
        }

        var mouse = _eyeManager.PixelToMap(_inputManager.MouseScreenPosition);
        var direction = GetSWReflectAim(user, mouse);
        if (!float.IsFinite(direction.X) || !float.IsFinite(direction.Y) ||
            direction.LengthSquared() < 0.0001f || !float.IsFinite(direction.LengthSquared()))
            direction = Vector2.Zero;
        else
            direction = Vector2.Normalize(direction);
        var changed = _lastReflectWeapon != weapon || Vector2.DistanceSquared(direction, _lastReflectAim) > 0.0001f;
        var interval = TimeSpan.FromSeconds(changed ? 0.1 : 0.5);
        if (_lastReflectWeapon == weapon && Timing.CurTime - _lastReflectAimSent < interval)
            return;
        RaisePredictiveEvent(new SWUpdateReflectAimEvent(GetNetEntity(weapon), direction));
        _lastReflectWeapon = weapon;
        _lastReflectAim = direction;
        _lastReflectAimSent = Timing.CurTime;
    }
}

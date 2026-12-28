using System.Numerics;
using Content.Shared._SW.ForceAbilities.SWMeleeWeaponSystem;

namespace Content.Shared.Weapons.Reflect;

public sealed partial class ReflectSystem
{
    private bool TrySWDirectedReflection(EntityUid reflector, float speed, out Vector2 velocity)
    {
        velocity = default;
        var ev = new SWGetReflectAimEvent();
        RaiseLocalEvent(reflector, ref ev);
        if (!ev.Valid)
            return false;

        velocity = _random.NextAngle(-ev.Spread / 2, ev.Spread / 2).RotateVec(ev.Direction) * speed;
        return true;
    }

    private bool TrySWSetProjectileRotation(EntityUid projectile, Vector2 oldVelocity, Vector2 newVelocity)
    {
        if (oldVelocity.LengthSquared() <= 0.0001f)
            return false;

        _transform.SetWorldRotation(projectile, _transform.GetWorldRotation(projectile) + newVelocity.ToAngle() - oldVelocity.ToAngle());
        return true;
    }
}

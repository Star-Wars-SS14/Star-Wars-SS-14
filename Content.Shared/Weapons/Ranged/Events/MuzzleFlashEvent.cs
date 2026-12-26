using Robust.Shared.Serialization;

namespace Content.Shared.Weapons.Ranged.Events;

/// <summary>
/// Raised whenever a muzzle flash client-side entity needs to be spawned.
/// </summary>
[Serializable, NetSerializable]
public sealed class MuzzleFlashEvent : EntityEventArgs
{
    public NetEntity Uid;
    public string Prototype;

    public Angle Angle;

    // SW: Optional ammo color used to tint the muzzle flash and its light.
    public Color? Color;

    public MuzzleFlashEvent(NetEntity uid, string prototype, Angle angle, Color? color = null)
    {
        Uid = uid;
        Prototype = prototype;
        Angle = angle;
        Color = color;
    }
}

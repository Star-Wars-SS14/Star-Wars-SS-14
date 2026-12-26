namespace Content.Shared._SW.Weapons.Ranged;

/// <summary>
/// Carries the plasma color of an SW muzzle flash prototype so the client can
/// tint both the flash sprite and the gun's point light without changing
/// shared gun events.
/// </summary>
[RegisterComponent]
public sealed partial class SWMuzzleFlashComponent : Component
{
    [DataField]
    public Color Color = Color.White;
}

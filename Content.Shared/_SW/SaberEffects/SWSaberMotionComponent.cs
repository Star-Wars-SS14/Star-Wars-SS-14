namespace Content.Shared._SW.SaberEffects;

/// <summary>Configuration for the visual blade; no gameplay properties are changed.</summary>
[RegisterComponent]
public sealed partial class SWSaberMotionComponent : Component
{
    [DataField] public bool DoubleBlade;
    [DataField] public float BladeLength = 0.988f;
    [DataField] public System.Numerics.Vector2 GripPivot = default;
}

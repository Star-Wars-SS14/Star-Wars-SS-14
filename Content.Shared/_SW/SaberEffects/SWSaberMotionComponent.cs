namespace Content.Shared._SW.SaberEffects;

/// <summary>Configuration for the visual blade; no gameplay properties are changed.</summary>
[RegisterComponent]
public sealed partial class SWSaberMotionComponent : Component
{
    [DataField] public bool DoubleBlade;
    [DataField] public float BladeLength = 1.05f;
}

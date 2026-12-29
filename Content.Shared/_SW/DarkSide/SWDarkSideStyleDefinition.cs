using Robust.Shared.Maths;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Shared._SW.DarkSide;

[DataDefinition]
public sealed partial class SWDarkSideStyle
{
    [DataField] public Color SkinTint;
    [DataField] public float SkinBlend;
    [DataField] public Color EyeColor;
    [DataField] public bool GlowingEyes;
    [DataField] public string? FaceState;
}

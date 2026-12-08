using System.Numerics;

namespace Content.Shared._SW.ZLevels;

/// <summary>An authored endpoint. Direction and rotated offset must point back from the other end.</summary>
[RegisterComponent]
public sealed partial class SWZPassageEndComponent : Component
{
    [DataField(required: true)] public int Direction;
    [DataField(required: true)] public SWZPassageKind Kind;
    [DataField] public Vector2 Offset;
}

public enum SWZPassageKind : byte
{
    Ladder,
    Stairs,
}

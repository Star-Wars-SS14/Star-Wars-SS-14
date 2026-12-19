using Robust.Shared.Map;

namespace Content.Shared._SW.ZLevels;

/// <summary>An interactable end of a shaft; the neighbouring end is resolved from map topology.</summary>
[RegisterComponent]
public sealed partial class SWZShaftEndComponent : Component
{
    [DataField(required: true)]
    public int Direction;

    // Runtime-only. The upper marker remembers the exact tile for backfilling.
    public Tile? OriginalSurface;
}

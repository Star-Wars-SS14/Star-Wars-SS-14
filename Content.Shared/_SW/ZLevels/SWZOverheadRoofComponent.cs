using Robust.Shared.GameStates;
using Content.Shared.Light.Components;

namespace Content.Shared._SW.ZLevels;

/// <summary>Derived roof coverage from the next layer, separate from manually painted roofs.</summary>
[RegisterComponent, UnsavedComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SWZOverheadRoofComponent : Component
{
    [AutoNetworkedField] public Dictionary<Vector2i, ulong> Coverage = new();

    public static (Vector2i Chunk, ulong Bit) GetAddress(Vector2i cell)
    {
        var chunk = SharedMapSystem.GetChunkIndices(cell, RoofComponent.ChunkSize);
        var offset = SharedMapSystem.GetChunkRelative(cell, RoofComponent.ChunkSize);
        return (chunk, 1UL << (offset.X + offset.Y * RoofComponent.ChunkSize));
    }

    public bool Covers(Vector2i cell)
    {
        var (chunk, bit) = GetAddress(cell);
        return Coverage.TryGetValue(chunk, out var mask) && (mask & bit) != 0;
    }
}

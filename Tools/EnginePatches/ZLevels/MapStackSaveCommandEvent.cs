using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Robust.Shared.GameObjects;

/// <summary>Lets a map feature save companion data through the normal savemap command.</summary>
public sealed class MapStackSaveCommandEvent(MapId map, ResPath path, ICommonSession? sender)
{
    public MapId Map { get; } = map;
    public ResPath Path { get; } = path;
    public ICommonSession? Sender { get; } = sender;
    public bool Handled;
    public bool Succeeded;
}

using Robust.Shared.GameStates;
using Robust.Shared.Maths;

namespace Content.Shared._SW.ZLevels;

/// <summary>A visual opening in the surface grid; it does not connect physics or interaction.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SWZRiftComponent : Component
{
    [AutoNetworkedField]
    public Box2 Aperture;

    [AutoNetworkedField]
    public NetEntity LowerMap;

    // Server-side PVS reference; never sent as component state.
    public EntityUid? LowerGrid;

    public const float ViewRange = 7f;
    public const int MaxViewDepth = 3;
}

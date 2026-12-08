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

    public const float ViewRange = 7f;
}

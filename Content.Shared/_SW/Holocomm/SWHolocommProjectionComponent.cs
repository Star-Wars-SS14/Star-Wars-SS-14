using System.Numerics;
using Robust.Shared.GameStates;

namespace Content.Shared._SW.Holocomm;

/// <summary>Screen-space hand anchors for the projection attached to a call participant.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SWHolocommProjectionComponent : Component
{
    [DataField, AutoNetworkedField] public Vector2 SouthOffset = new(-0.23f, 0.07f);
    [DataField, AutoNetworkedField] public Vector2 NorthOffset = new(0.20f, 0.07f);
    [DataField, AutoNetworkedField] public Vector2 EastOffset = new(-0.04f, 0.07f);
    [DataField, AutoNetworkedField] public Vector2 WestOffset = new(0.06f, 0.07f);
}

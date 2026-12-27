using Robust.Shared.GameStates;

namespace Content.Shared.Gravity;

/// <summary>
/// Forces an entity with <see cref="FloatingVisualsComponent"/> to play the floating animation
/// while the component is present, regardless of gravity.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ForcedFloatingComponent : Component;

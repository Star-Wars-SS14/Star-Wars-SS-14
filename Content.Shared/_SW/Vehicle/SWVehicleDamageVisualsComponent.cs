using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._SW.Vehicle;

/// <summary>
/// SW: marks a vehicle whose sprite switches to a damaged state at a damage threshold.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SWVehicleDamageVisualsComponent : Component
{
    /// <summary>
    /// Total damage at which the vehicle visually becomes damaged.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float DamagedThreshold = 400f;

    [DataField, AutoNetworkedField]
    public bool Damaged;
}

/// <summary>
/// SW: appearance key for the damaged sprite state of vehicles.
/// </summary>
[Serializable, NetSerializable]
public enum SWVehicleDamageVisuals : byte
{
    Damaged,
}

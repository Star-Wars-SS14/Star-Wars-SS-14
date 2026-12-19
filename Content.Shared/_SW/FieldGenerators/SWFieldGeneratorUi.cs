using Robust.Shared.Serialization;

namespace Content.Shared._SW.FieldGenerators;

[Serializable, NetSerializable]
public enum SWFieldGeneratorUiKey : byte { Key }

[Serializable, NetSerializable]
public sealed class SWFieldGeneratorUiState(
    bool particle, bool enabled, bool active, bool depleted, int radius, int charge, float currentRadius = 0) : BoundUserInterfaceState
{
    public readonly bool Particle = particle;
    public readonly bool Enabled = enabled;
    public readonly bool Active = active;
    public readonly bool Depleted = depleted;
    public readonly int Radius = radius;
    public readonly float CurrentRadius = currentRadius > 0f ? currentRadius : radius;
    public readonly int Charge = charge;
}

[Serializable, NetSerializable]
public sealed class SWFieldGeneratorPowerMessage(bool enabled) : BoundUserInterfaceMessage
{
    public readonly bool Enabled = enabled;
}

[Serializable, NetSerializable]
public sealed class SWFieldGeneratorRadiusMessage(int radius) : BoundUserInterfaceMessage
{
    public readonly int Radius = radius;
}

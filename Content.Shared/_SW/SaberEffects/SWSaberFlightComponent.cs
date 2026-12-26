using Robust.Shared.GameStates;

namespace Content.Shared._SW.SaberEffects;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SWSaberFlightComponent : Component
{
    [AutoNetworkedField]
    public bool Returning;

    [AutoNetworkedField]
    public uint FlightId;
}

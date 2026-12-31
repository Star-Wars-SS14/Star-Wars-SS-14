using Content.Shared.Preferences.Loadouts;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._SW.DarkSide;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class SWDarkSideCorruptionComponent : Component
{
    [AutoNetworkedField]
    public ProtoId<LoadoutPrototype>? Style;
}

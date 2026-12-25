using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._SW.SaberEffects;

[Serializable, NetSerializable]
public enum SWSaberForm : byte
{
    Duel,
    Power,
    Swift,
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SWSaberFormComponent : Component
{
    [AutoNetworkedField]
    public SWSaberForm Form = SWSaberForm.Duel;
}

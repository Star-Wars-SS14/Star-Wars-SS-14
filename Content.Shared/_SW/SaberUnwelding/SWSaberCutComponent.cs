using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Content.Shared.DoAfter;

namespace Content.Shared._SW.SaberUnwelding;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause(Dirty = true)]
public sealed partial class SWSaberCutComponent : Component
{
    [AutoNetworkedField, AutoPausedField] public TimeSpan Started;
    [AutoNetworkedField] public TimeSpan Duration;
    [AutoNetworkedField] public Color BladeColor;
}

[Serializable, NetSerializable]
public sealed partial class SWSaberCutDoAfterEvent : SimpleDoAfterEvent {}

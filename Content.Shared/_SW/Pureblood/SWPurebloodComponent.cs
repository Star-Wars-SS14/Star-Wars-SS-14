using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
namespace Content.Shared._SW.Pureblood;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[AutoGenerateComponentPause]
public sealed partial class SWPurebloodComponent : Component
{
    [DataField] public EntProtoId RageAction = "SWPurebloodRageAction";
    [DataField] public EntProtoId RageEffect = "EffectVoidBlink";
    [DataField] public SoundSpecifier RageSound = new SoundPathSpecifier("/Audio/Effects/soft_thump.ogg");
    [DataField] public float EchoRadius = 12f;
    [DataField] public float EchoDelay = 12f;
    [DataField] public float RageDuration = 10f;
    [DataField] public float ExhaustionDuration = 20f;
    [DataField, AutoNetworkedField] public float InjuryCompensation = 0.4f;
    [DataField, AutoNetworkedField] public float StaminaDamageMultiplier = 0.8f;
    [DataField, AutoNetworkedField] public float ExhaustionSpeed = 0.9f;
    public EntityUid? ActionEntity;
    [AutoPausedField] public TimeSpan EchoReady;
    [AutoPausedField] public TimeSpan PhaseEnd;
    [AutoNetworkedField] public SWPurebloodPhase Phase;
}

[Serializable, NetSerializable]
public enum SWPurebloodPhase : byte
{
    None,
    Rage,
    Exhaustion,
}

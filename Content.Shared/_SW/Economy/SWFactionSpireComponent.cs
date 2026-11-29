using Content.Shared._SW.Economy.Prototypes;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._SW.Economy;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class SWFactionSpireComponent : Component
{
    [DataField, AutoNetworkedField]
    public string OwnerFaction = string.Empty;

    [DataField, AutoNetworkedField]
    public string CapturingFaction = string.Empty;

    [DataField, AutoNetworkedField]
    public bool IsCapturing;

    [DataField, AutoNetworkedField]
    public float CaptureProgress;

    [DataField, AutoNetworkedField]
    public float PayoutProgress;

    [DataField, AutoNetworkedField]
    public bool BeamActive;

    [DataField]
    public float CaptureTime = 180f;

    [DataField]
    public float PayoutInterval = 120f;

    [DataField]
    public float PayoutAmount = 150f;

    [DataField]
    public ProtoId<SWCurrencyPrototype> PayoutCurrency = "SWEmpireCreditCurrency";

    [DataField]
    public float BeamDuration = 0.56f;

    [DataField]
    public string? SpireName;

    // Sounds and the card container id are prototype-configurable, not hardcoded
    // in the system (lead review).
    [DataField]
    public SoundSpecifier RewritingSound = new SoundPathSpecifier("/Audio/_SW/Spire/rewriting.ogg");

    [DataField]
    public SoundSpecifier RewritingEndSound = new SoundPathSpecifier("/Audio/_SW/Spire/rewriting_end.ogg");

    [DataField]
    public SoundSpecifier CancelSound = new SoundPathSpecifier("/Audio/_SW/Spire/spire_cancel.ogg");

    [DataField]
    public SoundSpecifier ButtonSound = new SoundPathSpecifier("/Audio/_SW/board/beep_board.ogg");

    [DataField]
    public string CardContainerId = "storagebase";

    // Server-only runtime state (not networked).
    public EntityUid? RewritingStream;
    public float BeamTimer;
    public bool HadCard;
    public float PushTimer;
}
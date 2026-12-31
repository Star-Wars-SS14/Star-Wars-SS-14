using Content.Shared.Construction.Prototypes;
using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.SaberUnwelding;

[RegisterComponent]
public sealed partial class SWSaberUnweldingComponent : Component
{
    public EntityUid? CuttingTarget;
    [DataField] public float DoorDuration = 15f;
    [DataField] public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Items/welder.ogg");
    [DataField] public List<SWSaberCutStep> WallSteps = new();
}

[DataDefinition]
public sealed partial class SWSaberCutStep
{
    [DataField(required: true)] public ProtoId<ConstructionGraphPrototype> Graph;
    [DataField(required: true)] public string Node = string.Empty;
    [DataField(required: true)] public string Target = string.Empty;
    [DataField(required: true)] public int Step;
    [DataField(required: true)] public float Duration;
}

[RegisterComponent]
public sealed partial class SWActiveSaberCutComponent : Component
{
    public EntityUid User;
    public EntityUid Sword;
    public SWSaberCutStep? WallStep;
    public int? EdgeIndex;
    public DoAfterId? DoAfter;
    public EntityUid? Sound;
}

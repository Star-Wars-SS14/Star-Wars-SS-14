using Content.Shared.Tools;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.SabotageCase;

[RegisterComponent]
public sealed partial class SWSabotageCaseComponent : Component
{
    [DataField] public HashSet<EntProtoId> Combat = new();
    [DataField] public HashSet<EntProtoId> Charges = new();
    [DataField] public HashSet<EntProtoId> Support = new();
    [DataField] public int MaxItems = 3;
    [DataField] public int MaxCombat = 2;
    [DataField] public ProtoId<ToolQualityPrototype> DisarmQuality = "Pulsing";
    [DataField] public TimeSpan InstallDelay = TimeSpan.FromSeconds(5);
    [DataField] public TimeSpan DisarmDelay = TimeSpan.FromSeconds(5);
    public bool Installing;
    [DataField] public bool Installed;
    public bool Releasing;
}

[RegisterComponent]
public sealed partial class SWSabotagePayloadComponent : Component;

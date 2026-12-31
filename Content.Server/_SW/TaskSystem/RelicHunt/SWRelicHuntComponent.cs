using Robust.Shared.Prototypes;

namespace Content.Server._SW.TaskSystem.RelicHunt;

[RegisterComponent]
public sealed partial class SWRelicHuntComponent : Component
{
    [DataField] public SWRelicHuntSettings? Settings;
    public EntityUid? Source;
    public EntityUid? RelicEntity;
    public EntityUid? BoxEntity;
    public bool MissionInitialized;
    public bool HintCleared;
}

[RegisterComponent]
public sealed partial class SWRelicHuntBoxComponent : Component
{
    public EntityUid Task;
}

[DataDefinition]
public sealed partial class SWRelicHuntSettings
{
    [DataField(required: true)] public EntProtoId Box;
    [DataField(required: true)] public EntProtoId Relic;
    [DataField(required: true)] public Dictionary<string, EntProtoId> Counters = new();
    [DataField(required: true)] public int CoordinateStep;
    [DataField(required: true)] public string Hint = string.Empty;
    [DataField(required: true)] public string DiscoveredHint = string.Empty;
}

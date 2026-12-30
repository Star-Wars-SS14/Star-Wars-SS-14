using Robust.Shared.Prototypes;

namespace Content.Server._SW.TaskSystem.RelicHunt;

[RegisterComponent]
public sealed partial class SWRelicHuntComponent : Component
{
    [DataField] public EntProtoId Box = "SWBoxWoodSmallLootEasy";
    [DataField] public EntProtoId Relic = "SWMandalorianRelic";
    [DataField] public Dictionary<string, EntProtoId> Counters = new();
    [DataField] public List<string> Factions = new();
    public EntityUid? Source;
    public EntityUid? RelicEntity;
    public EntityUid? BoxEntity;
    public bool Initialized;
    public bool HintCleared;
}

[RegisterComponent]
public sealed partial class SWRelicHuntBoxComponent : Component
{
    public EntityUid Task;
}

using Robust.Shared.Prototypes;
using Content.Shared.Radio;

namespace Content.Server._SW.TaskSystem.RadioMissions;

[RegisterComponent]
public sealed partial class SWRadioMissionComponent : Component
{
    [DataField(required: true)] public EntProtoId Target;
    [DataField(required: true)] public EntProtoId Portable;
    [DataField(required: true)] public EntProtoId Installed;
    [DataField(required: true)] public float Distance;
    [DataField(required: true)] public TimeSpan Duration;
    [DataField] public TimeSpan? BroadcastInterval;
    [DataField] public ProtoId<RadioChannelPrototype>? BroadcastChannel;
    [DataField] public List<LocId> Broadcasts = new();
    [DataField] public SWHiddenRadioCountertask? HiddenCountertask;
    public EntityUid? TargetEntity;
    public EntityUid? Device;
    public TimeSpan? Started;
    public TimeSpan NextBroadcast;
    public bool MissionInitialized;
    public bool Resolved;
    public bool Won;
    public bool MicrophoneOn;
}

[RegisterComponent]
public sealed partial class SWRadioMissionDeviceComponent : Component
{
    public EntityUid? Task;
    public bool Installed;
}

[DataDefinition]
public sealed partial class SWHiddenRadioCountertask
{
    [DataField(required: true)] public string Faction = string.Empty;
    [DataField(required: true)] public EntProtoId Task;
}

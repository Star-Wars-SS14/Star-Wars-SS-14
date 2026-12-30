using Robust.Shared.Prototypes;
using Content.Shared.Radio;

namespace Content.Server._SW.TaskSystem.RadioMissions;

[RegisterComponent]
public sealed partial class SWRadioMissionComponent : Component
{
    [DataField(required: true)] public EntProtoId Target;
    [DataField(required: true)] public EntProtoId Portable;
    [DataField(required: true)] public EntProtoId Installed;
    [DataField] public float Distance = 3;
    [DataField] public TimeSpan Duration = TimeSpan.FromSeconds(300);
    [DataField] public TimeSpan BroadcastInterval = TimeSpan.FromSeconds(30);
    [DataField] public ProtoId<RadioChannelPrototype> BroadcastChannel = "Common";
    [DataField] public List<LocId> Broadcasts = new();
    [DataField] public EntProtoId? HiddenCountertask;
    [DataField] public string CounterFaction = "EmpireFaction";
    public EntityUid? TargetEntity;
    public EntityUid? Device;
    public TimeSpan? Started;
    public TimeSpan NextBroadcast;
    public bool Initialized;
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

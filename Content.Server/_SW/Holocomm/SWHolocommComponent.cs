using Content.Shared.Radio;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.Holocomm;

/// <summary>Configuration and private, per-device receiver state. Never networked.</summary>
[RegisterComponent]
public sealed partial class SWHolocommComponent : Component
{
    [DataField] public string Faction = string.Empty;
    [DataField] public Dictionary<string, List<ProtoId<RadioChannelPrototype>>> FactionChannels = new();
    [DataField] public List<ProtoId<JobPrototype>> CommandJobs = new();
    [DataField] public List<ProtoId<JobPrototype>> RotationJobs = new();
    [DataField] public ProtoId<RadioChannelPrototype> Carrier = "SWHolocommCarrier";
    [DataField] public int MinFrequency = 10000;
    [DataField] public int MaxFrequency = 99999;
    [DataField] public int MinNumber = 100000;
    [DataField] public int MaxNumber = 999999;
    [DataField] public float RequestDelay = 0.25f;

    public bool PresetsInitialized;
    public Dictionary<string, int> Presets = new();
    public string Selected = "free";
    public string? OriginalDefault;
}


[RegisterComponent]
public sealed partial class SWHolocommWearingComponent : Component;

/// <summary>Marks a specifically configured, installed base intercom as a fixed-frequency endpoint.</summary>
[RegisterComponent]
public sealed partial class SWHolocommIntercomComponent : Component
{
    [DataField(required: true)] public ProtoId<RadioChannelPrototype> Channel;
}

/// <summary>Spawner-provided ghost-role identity, bound once to its first actual mind.</summary>
[RegisterComponent]
public sealed partial class SWHolocommGhostIdentityComponent : Component
{
    public ProtoId<JobPrototype> Job;
    public EntityUid? Mind;
}

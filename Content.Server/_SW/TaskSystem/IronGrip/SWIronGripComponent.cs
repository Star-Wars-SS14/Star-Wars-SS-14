namespace Content.Server._SW.TaskSystem.IronGrip;

[RegisterComponent]
public sealed partial class SWIronGripComponent : Component
{
    [DataField(required: true)] public int RequiredSpireCount;
    [DataField(required: true)] public TimeSpan HoldDuration;
    public bool MissionInitialized;
    public TimeSpan? HoldSince;
    public TimeSpan? LastUpdate;
}

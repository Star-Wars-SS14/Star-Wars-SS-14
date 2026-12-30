namespace Content.Server._SW.TaskSystem.IronGrip;

[RegisterComponent]
public sealed partial class SWIronGripComponent : Component
{
    [DataField] public int RequiredSpireCount = 3;
    [DataField] public TimeSpan HoldDuration = TimeSpan.FromSeconds(600);
    public bool Initialized;
    public TimeSpan? HoldSince;
    public TimeSpan? LastUpdate;
}

using Content.Shared._SW.TaskSystem;

namespace Content.Server._SW.TaskSystem.PairedObjective;

[RegisterComponent]
public sealed partial class SWPairedObjectiveComponent : Component
{
    public bool Resolved;
    public bool Won;
    public Entity<SWTaskComponent>? Counterpart;
}

[RegisterComponent]
public sealed partial class SWPairedObjectiveCounterpartComponent : Component
{
    public EntityUid Source;
}

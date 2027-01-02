using Content.Shared.Actions;

namespace Content.Shared._SW.ForceAbilities.Mastery;

public sealed partial class SWForceSenseEvent : InstantActionEvent
{
    [DataField(required: true)]
    public float Radius;
}

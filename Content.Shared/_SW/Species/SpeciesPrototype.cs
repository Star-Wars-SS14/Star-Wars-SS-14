namespace Content.Shared.Humanoid.Prototypes;

public sealed partial class SpeciesPrototype
{
    [DataField("swWhitelist")]
    public bool SWWhitelist;

    [DataField("swRequireExplicitJobs")]
    public bool SWRequireExplicitJobs;
}

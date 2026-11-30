using Content.Shared.Radio;
using Content.Shared.Random;
using Content.Shared.Roles;
using Content.Shared.StatusIcon;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Shared._SW.TaskSystem;

[RegisterComponent]
public sealed partial class SWFactionComponent : Component
{
    [DataField]
    public string Name;

    [DataField]
    public int StartScore = 0;

    public int CurrentScore = 0;

    [DataField]
    public bool IsMajor = false;

    [DataField]
    public List<ProtoId<JobPrototype>> RelatedJobs = new();

    [DataField]
    public Dictionary<ProtoId<JobPrototype>, int> CommandRanks = new();

    // Spire presentation lives on the faction prototype so client visuals and
    // server radio routing read one source of truth instead of code dictionaries.
    [DataField]
    public string SpireScreenSuffix = "none";

    [DataField]
    public Color SpireGlowColor = Color.White;

    [DataField]
    public ProtoId<RadioChannelPrototype>? SpireRadioChannel;

    // Faction emblem shown in the spire monitor list (job-icon prototype).
    [DataField]
    public ProtoId<JobIconPrototype>? SpireMonitorIcon;
}
using Content.Shared.Roles;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._SW.Access;

/// <summary>Restricts an ID console to the configured faction's jobs and leadership.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class SWFactionIdConsoleComponent : Component
{
    [DataField] public List<ProtoId<DepartmentPrototype>> Departments = new();
    [DataField] public ProtoId<JobPrototype> LeaderJob;
    [DataField] public List<ProtoId<JobPrototype>> DepartmentHeads = new();

    public HashSet<ProtoId<JobPrototype>> GetJobs(IPrototypeManager prototypes)
    {
        var jobs = new HashSet<ProtoId<JobPrototype>>();
        foreach (var department in Departments)
            if (prototypes.TryIndex(department, out var prototype))
                jobs.UnionWith(prototype.Roles);
        return jobs;
    }
}

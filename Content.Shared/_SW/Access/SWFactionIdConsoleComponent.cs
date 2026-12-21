using Content.Shared.Roles;
using Content.Shared.Access;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._SW.Access;

/// <summary>Restricts an ID console to the configured faction's jobs and leadership.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SWFactionIdConsoleComponent : Component
{
    public const string PrivilegedIdCardSlotId = "IdCardConsole-privilegedId";
    public const string TargetIdCardSlotId = "IdCardConsole-targetId";
    [DataField, AutoNetworkedField] public List<ProtoId<AccessLevelPrototype>> AccessLevels = new();
    [DataField, AutoNetworkedField] public List<ProtoId<DepartmentPrototype>> Departments = new();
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

[Serializable, NetSerializable]
public enum SWFactionIdConsoleUiKey : byte { Key }

[Serializable, NetSerializable]
public sealed class SWFactionIdConsoleWriteMessage : BoundUserInterfaceMessage
{
    public string FullName;
    public string JobTitle;
    public List<ProtoId<AccessLevelPrototype>> AccessList;
    public ProtoId<JobPrototype>? JobPrototype;
    public NetEntity? PrivilegedId;
    public NetEntity? TargetId;

    public SWFactionIdConsoleWriteMessage(string fullName, string jobTitle, List<ProtoId<AccessLevelPrototype>> accessList,
        ProtoId<JobPrototype>? jobPrototype, NetEntity? privilegedId, NetEntity? targetId)
    {
        FullName = fullName;
        JobTitle = jobTitle;
        AccessList = accessList;
        JobPrototype = jobPrototype;
        PrivilegedId = privilegedId;
        TargetId = targetId;
    }
}

[Serializable, NetSerializable]
public sealed class SWFactionIdConsoleState : BoundUserInterfaceState
{
    public bool Authorized;
    public NetEntity? PrivilegedId;
    public NetEntity? TargetId;
    public string PrivilegedName = string.Empty;
    public string TargetName = string.Empty;
    public string? FullName;
    public string? JobTitle;
    public ProtoId<JobPrototype> JobPrototype;
    public List<ProtoId<AccessLevelPrototype>> Access = new();
    public List<ProtoId<AccessLevelPrototype>> Allowed = new();
}

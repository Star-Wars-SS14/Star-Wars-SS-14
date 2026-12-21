using System.Linq;
using Content.Server.Access.Components;
using Content.Shared._SW.Access;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;
using static Content.Shared.Access.Components.IdCardConsoleComponent;

namespace Content.Server.Access.Systems;

public sealed partial class IdCardConsoleSystem
{
    private bool ValidateConsoleWrite(EntityUid uid, IdCardConsoleComponent console, WriteToTargetIdMessage message,
        out HashSet<ProtoId<AccessLevelPrototype>>? permissions)
    {
        permissions = null;
        if (!TryComp<SWFactionIdConsoleComponent>(uid, out var faction))
            return true;
        var valid = ValidateFactionWrite(console, faction, message, out var factionPermissions);
        permissions = factionPermissions;
        return valid;
    }

    private IdCardConsoleBoundUserInterfaceState FactionConsoleState(EntityUid uid, IdCardConsoleComponent console,
        IdCardConsoleBoundUserInterfaceState state)
    {
        if (!TryComp<SWFactionIdConsoleComponent>(uid, out var faction))
            return state;
        var authorized = TryGetFactionPermissions(console, faction, out var permissions);
        return new IdCardConsoleBoundUserInterfaceState(state.IsPrivilegedIdPresent, authorized, state.IsTargetIdPresent,
            state.TargetIdFullName, state.TargetIdJobTitle,
            state.TargetIdAccessList?.Intersect(console.AccessLevels).ToList(),
            authorized ? permissions.ToList() : new(), state.TargetIdJobPrototype, state.PrivilegedIdName, state.TargetIdName)
        {
            SWPrivilegedId = console.PrivilegedIdSlot.Item is { } privileged ? GetNetEntity(privileged) : null,
            SWTargetId = console.TargetIdSlot.Item is { } target ? GetNetEntity(target) : null,
        };
    }

    private bool TryGetFactionPermissions(IdCardConsoleComponent console, SWFactionIdConsoleComponent faction,
        out HashSet<ProtoId<AccessLevelPrototype>> permissions)
    {
        permissions = new();
        if (console.PrivilegedIdSlot.Item is not { Valid: true } card ||
            !TryComp<PresetIdCardComponent>(card, out var preset) || preset.JobName is not { } job ||
            !TryComp<AccessComponent>(card, out var access) || !access.Enabled)
            return false;

        if (job == faction.LeaderJob)
            permissions.UnionWith(console.AccessLevels);
        else if (faction.DepartmentHeads.Contains(job))
            permissions.UnionWith(access.Tags.Intersect(console.AccessLevels));
        else
            return false;
        return true;
    }

    private bool ValidateFactionWrite(IdCardConsoleComponent console, SWFactionIdConsoleComponent faction,
        WriteToTargetIdMessage message, out HashSet<ProtoId<AccessLevelPrototype>> permissions)
    {
        permissions = new();
        if (message.FullName == null || message.JobTitle == null || message.AccessList == null ||
            console.PrivilegedIdSlot.Item is not { Valid: true } privileged ||
            console.TargetIdSlot.Item is not { Valid: true } target ||
            message.SWPrivilegedId != GetNetEntity(privileged) || message.SWTargetId != GetNetEntity(target) ||
            !TryComp<IdCardComponent>(target, out _) || !TryComp<AccessComponent>(target, out var targetAccess) ||
            !TryGetFactionPermissions(console, faction, out permissions))
            return false;

        if (message.JobPrototype is { } job &&
            (!faction.GetJobs(ProtoMan).Contains(job) || !ProtoMan.TryIndex(job, out JobPrototype? _)))
            return false;
        if (message.AccessList.Any(tag => !console.AccessLevels.Contains(tag)))
            return false;
        var current = targetAccess.Tags.Intersect(console.AccessLevels).ToHashSet();
        var requested = message.AccessList.ToHashSet();
        return current.Except(requested).Concat(requested.Except(current)).All(permissions.Contains);
    }
}

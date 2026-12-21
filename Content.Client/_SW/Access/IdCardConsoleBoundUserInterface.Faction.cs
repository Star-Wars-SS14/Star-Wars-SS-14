using Content.Shared._SW.Access;
using Content.Shared.Access;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;
using static Content.Shared.Access.Components.IdCardConsoleComponent;

namespace Content.Client.Access.UI;

public sealed partial class IdCardConsoleBoundUserInterface
{
    internal SWFactionIdConsoleComponent? GetFaction() =>
        EntMan.TryGetComponent<SWFactionIdConsoleComponent>(Owner, out var faction) ? faction : null;

    internal void SubmitFactionData(string name, string title, List<ProtoId<AccessLevelPrototype>> access,
        ProtoId<JobPrototype>? job, NetEntity? privileged, NetEntity? target)
    {
        SendMessage(new WriteToTargetIdMessage(name, title, access, job)
        {
            SWPrivilegedId = privileged,
            SWTargetId = target,
        });
    }
}

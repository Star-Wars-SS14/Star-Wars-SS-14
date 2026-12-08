using System;
using System.Linq;
using Content.Server.Administration;
using Content.Shared.Administration;
using Content.Shared.Maps;
using Robust.Shared.Console;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.ZLevels;

[AdminCommand(AdminFlags.Round | AdminFlags.Mapping)]
public sealed class SWZDraftRoundCommand : LocalizedEntityCommands
{
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly SWZDraftRoundSystem _rounds = default!;

    public override string Command => "swzdraftround";

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args) => args.Length == 1
        ? CompletionResult.FromHintOptions(_prototypes.EnumeratePrototypes<GameMapPrototype>()
            .Select(p => p.ID).Append("clear"), "game map template")
        : CompletionResult.Empty;

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args is ["clear"])
        {
            _rounds.Clear();
            shell.WriteLine(Loc.GetString("sw-zdraft-round-cleared"));
            return;
        }

        if (!_rounds.Enabled)
        {
            shell.WriteError(Loc.GetString("sw-zdraft-unsafe-round"));
            return;
        }

        if (args.Length is < 2 or > 3 || !_prototypes.TryIndex<GameMapPrototype>(args[0], out var template))
        {
            shell.WriteError(Help);
            return;
        }

        var owner = shell.Player?.UserId;
        if (args.Length == 3 && Guid.TryParse(args[2], out var account) && account != Guid.Empty)
            owner = new NetUserId(account);
        else if (args.Length == 3 || owner == null)
        {
            shell.WriteError(Help);
            return;
        }

        if (!_rounds.TrySchedule(template, owner.Value, args[1]))
        {
            shell.WriteError(Loc.GetString("sw-zdraft-round-missing"));
            return;
        }

        shell.WriteLine(Loc.GetString("sw-zdraft-round-scheduled",
            ("path", args[1]), ("map", template.MapName)));
    }
}

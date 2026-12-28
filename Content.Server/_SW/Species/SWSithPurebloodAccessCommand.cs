using System.IO;
using Content.Server.Administration;
using Content.Server.Database;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._SW.Species;

[AdminCommand(AdminFlags.Ban)]
public sealed class SWSithPurebloodAccessCommand : LocalizedCommands
{
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private IEntityManager _entities = default!;

    public override string Command => "sithspecieswl";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 2 || args[0] is not ("add" or "remove" or "get"))
        {
            shell.WriteLine(Help);
            return;
        }

        var player = await _locator.LookupIdByNameOrIdAsync(args[1]);
        if (player == null)
        {
            shell.WriteError(Loc.GetString("cmd-jobwhitelist-player-not-found", ("player", args[1])));
            return;
        }

        var access = _entities.System<SWSithPurebloodAccessSystem>();
        try
        {
            if (args[0] != "get")
                access.SetAllowed(player.UserId, args[0] == "add");
            shell.WriteLine(Loc.GetString(access.IsAllowed(player.UserId) ? "sw-sith-wl-yes" : "sw-sith-wl-no", ("player", player.Username)));
        }
        catch (IOException)
        {
            shell.WriteError(Loc.GetString("sw-sith-wl-error"));
        }
        catch (UnauthorizedAccessException)
        {
            shell.WriteError(Loc.GetString("sw-sith-wl-error"));
        }
    }
}

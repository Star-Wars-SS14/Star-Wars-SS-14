using System.IO;
using System.Linq;
using Content.Server.Administration;
using Content.Server.Database;
using Content.Shared._SW.Species;
using Content.Shared.Administration;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.Species;

[AdminCommand(AdminFlags.Ban)]
public sealed partial class SWSpeciesAccessCommand : LocalizedCommands
{
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    public override string Command => "specieswl";

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args) =>
        args.Length switch
        {
            1 => CompletionResult.FromHintOptions(new[] { "add", "remove", "get" }, Loc.GetString("cmd-specieswl-action")),
            3 => CompletionResult.FromHintOptions(_prototypes.EnumeratePrototypes<SpeciesPrototype>()
                .Where(species => species.SWWhitelist).Select(species => species.ID), Loc.GetString("cmd-specieswl-species")),
            _ => CompletionResult.Empty,
        };

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length < 2 || args.Length > 3 || args[0] is not ("add" or "remove" or "get") ||
            (args[0] != "get" && args.Length != 3))
        {
            shell.WriteLine(Help);
            return;
        }

        if (args.Length == 3 && !SWSpeciesAccess.RequiresWhitelist(_prototypes, args[2]))
        {
            shell.WriteError(Loc.GetString("sw-species-wl-invalid", ("species", args[2])));
            return;
        }

        var player = await _locator.LookupIdByNameOrIdAsync(args[1]);
        if (player == null)
        {
            shell.WriteError(Loc.GetString("cmd-jobwhitelist-player-not-found", ("player", args[1])));
            return;
        }

        var access = _entities.System<SWSpeciesAccessSystem>();
        try
        {
            if (args.Length == 2)
            {
                var allowed = access.GetAllowed(player.UserId);
                shell.WriteLine(Loc.GetString("sw-species-wl-list", ("player", player.Username),
                    ("species", allowed.Length == 0 ? Loc.GetString("sw-species-wl-empty") : string.Join(", ", allowed))));
                return;
            }

            if (args[0] != "get")
                access.SetAllowed(player.UserId, args[2], args[0] == "add");
            shell.WriteLine(Loc.GetString(access.IsAllowed(player.UserId, args[2]) ? "sw-species-wl-yes" : "sw-species-wl-no",
                ("player", player.Username), ("species", args[2])));
        }
        catch (IOException)
        {
            shell.WriteError(Loc.GetString("sw-species-wl-error"));
        }
        catch (UnauthorizedAccessException)
        {
            shell.WriteError(Loc.GetString("sw-species-wl-error"));
        }
    }
}

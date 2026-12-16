using System.Linq;
using Content.Server.Administration;
using Content.Server.GameTicking;
using Content.Shared._SW.ZLevels;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.ZLevels;

[AdminCommand(AdminFlags.Server | AdminFlags.Mapping)]
public sealed class SWZMappingCommand : LocalizedEntityCommands
{
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly SWZAuthoringSystem _authoring = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    public override string Command => "swzmap";

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args) => args.Length == 1
        ? CompletionResult.FromHintOptions(_prototypes.EnumeratePrototypes<SWZStackPrototype>().Select(p => p.ID), "stack")
        : CompletionResult.Empty;

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1 || shell.Player is not { AttachedEntity: { } viewer } player ||
            !_prototypes.TryIndex<SWZStackPrototype>(args[0], out var definition))
        {
            shell.WriteError(Help);
            return;
        }

        if (EntityManager.GetComponent<MetaDataComponent>(viewer).EntityPrototype?.ID != ServerGameTicker.AdminObserverPrototypeName.Id)
            shell.ExecuteCommand("aghost");

        if (player.AttachedEntity is not { } mapper ||
            EntityManager.GetComponent<MetaDataComponent>(mapper).EntityPrototype?.ID != ServerGameTicker.AdminObserverPrototypeName.Id ||
            !_authoring.TryLoad(definition, out var entry, player.UserId))
        {
            shell.WriteError(Loc.GetString("cmd-swzmap-load-failed"));
            return;
        }

        _transform.SetMapCoordinates(mapper, entry);
        shell.RemoteExecuteCommand("swzmappingview");
        shell.WriteLine(Loc.GetString("cmd-swzmap-loaded", ("stack", definition.ID)));
    }
}

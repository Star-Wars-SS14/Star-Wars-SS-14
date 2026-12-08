using Content.Client.Administration.Managers;
using Content.Client.Mapping;
using Content.Shared.Administration;
using Robust.Client.State;
using Robust.Shared.Console;

namespace Content.Client._SW.ZLevels;

internal sealed class SWZMappingViewCommand : IConsoleCommand
{
    [Dependency] private readonly IClientAdminManager _admin = default!;
    [Dependency] private readonly IStateManager _stateManager = default!;
    public string Command => "swzmappingview";
    public string Description => "Enters the map editor after loading an authoring stack.";
    public string Help => "swzmappingview";

    public void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (!_admin.HasFlag(AdminFlags.Server | AdminFlags.Mapping))
            return;

        if (_stateManager.CurrentState is not MappingState)
            _stateManager.RequestStateChange<MappingState>();
        shell.ExecuteCommand("mappingclientsidesetup");
    }
}

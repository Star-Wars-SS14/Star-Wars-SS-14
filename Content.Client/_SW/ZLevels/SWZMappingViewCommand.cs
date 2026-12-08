using Content.Client.Administration.Managers;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Client._SW.ZLevels;

internal sealed class SWZMappingViewCommand : LocalizedEntityCommands
{
    [Dependency] private readonly IClientAdminManager _admin = default!;
    [Dependency] private readonly SWZLayerClientSystem _layers = default!;
    public override string Command => "swzmappingview";
    public override string Description => "Enters the map editor after loading an authoring stack.";
    public override string Help => "swzmappingview";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (!_admin.HasFlag(AdminFlags.Server | AdminFlags.Mapping))
            return;

        _layers.RequestEditor();
    }
}

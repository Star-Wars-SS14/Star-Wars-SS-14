using Content.Client.Administration.Managers;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Client._SW.ZLevels;

internal sealed partial class SWZMappingViewCommand : LocalizedEntityCommands
{
    [Dependency] private IClientAdminManager _admin = default!;
    [Dependency] private SWZLayerClientSystem _layers = default!;
    public override string Command => "swzmappingview";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (!_admin.HasFlag(AdminFlags.Server | AdminFlags.Mapping))
            return;

        _layers.RequestEditor();
    }
}

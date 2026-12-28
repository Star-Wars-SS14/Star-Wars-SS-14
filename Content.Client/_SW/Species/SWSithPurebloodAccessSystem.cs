using Content.Client.Lobby;
using Content.Shared._SW.Species;
using Robust.Client.UserInterface;
using Robust.Client;

namespace Content.Client._SW.Species;

public sealed partial class SWSithPurebloodAccessSystem : EntitySystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IBaseClient _client = default!;
    public bool Allowed { get; private set; }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<SWSithPurebloodAccessEvent>(OnAccess);
        _client.RunLevelChanged += OnRunLevelChanged;
    }

    public override void Shutdown()
    {
        _client.RunLevelChanged -= OnRunLevelChanged;
        Allowed = false;
        base.Shutdown();
    }

    private void OnRunLevelChanged(object? sender, RunLevelChangedEventArgs ev)
    {
        if (ev.NewLevel == ClientRunLevel.Initialize)
            Allowed = false;
    }

    private void OnAccess(SWSithPurebloodAccessEvent ev)
    {
        Allowed = ev.Allowed;
        _ui.GetUIController<LobbyUIController>().RefreshSithSpeciesAccess();
    }
}

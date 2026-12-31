using Content.Client.Lobby;
using Content.Shared._SW.Species;
using Robust.Client.UserInterface;
using Robust.Client;

namespace Content.Client._SW.Species;

public sealed partial class SWSpeciesAccessSystem : EntitySystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IBaseClient _client = default!;
    private readonly HashSet<string> _allowed = new();

    public event Action? Updated;

    public bool IsAllowed(string species) => _allowed.Contains(species);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<SWSpeciesAccessEvent>(OnAccess);
        _client.RunLevelChanged += OnRunLevelChanged;
    }

    public override void Shutdown()
    {
        _client.RunLevelChanged -= OnRunLevelChanged;
        _allowed.Clear();
        base.Shutdown();
    }

    private void OnRunLevelChanged(object? sender, RunLevelChangedEventArgs ev)
    {
        if (ev.NewLevel == ClientRunLevel.Initialize)
            _allowed.Clear();
    }

    private void OnAccess(SWSpeciesAccessEvent ev)
    {
        _allowed.Clear();
        _allowed.UnionWith(ev.Allowed);
        Updated?.Invoke();
        _ui.GetUIController<LobbyUIController>().RefreshSpeciesAccess();
    }
}

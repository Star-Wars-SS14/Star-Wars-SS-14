namespace Content.Client.Lobby;

public sealed partial class LobbyUIController
{
    public void RefreshSpeciesAccess() => _profileEditor?.RefreshSpecies();
}

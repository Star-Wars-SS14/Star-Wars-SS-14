using System.IO;
using Content.Shared._SW.Species;
using Robust.Server.Player;
using Robust.Shared.ContentPack;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._SW.Species;

/// <summary>Persistent, account-specific access to the Sith Pureblood species.</summary>
public sealed partial class SWSithPurebloodAccessSystem : EntitySystem
{
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private IPlayerManager _players = default!;
    private static readonly ResPath Directory = new("/sw_species_access");

    public override void Initialize()
    {
        base.Initialize();
        _resources.UserData.CreateDir(Directory);
        _players.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    public override void Shutdown()
    {
        _players.PlayerStatusChanged -= OnPlayerStatusChanged;
        base.Shutdown();
    }

    private static ResPath PathFor(NetUserId user) => new($"/sw_species_access/{user.UserId:D}");

    public bool IsAllowed(NetUserId user) => _resources.UserData.Exists(PathFor(user));

    public void SetAllowed(NetUserId user, bool allowed)
    {
        var path = PathFor(user);
        if (allowed && !_resources.UserData.Exists(path))
        {
            using var stream = _resources.UserData.Open(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        }
        else if (!allowed)
        {
            _resources.UserData.Delete(path);
        }

        if (_players.TryGetSessionById(user, out var session))
            SendAccess(session);
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.InGame)
            SendAccess(args.Session);
    }

    private void SendAccess(ICommonSession session) =>
        RaiseNetworkEvent(new SWSithPurebloodAccessEvent(IsAllowed(session.UserId)), session);
}

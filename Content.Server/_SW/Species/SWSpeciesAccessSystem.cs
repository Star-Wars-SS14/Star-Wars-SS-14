using System.IO;
using System.Linq;
using System.Text;
using Content.Shared._SW.Species;
using Content.Shared.Humanoid.Prototypes;
using Robust.Server.Player;
using Robust.Shared.ContentPack;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._SW.Species;

/// <summary>Persistent, account-specific access to restricted species.</summary>
public sealed partial class SWSpeciesAccessSystem : EntitySystem
{
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    private static readonly ResPath Directory = new("/sw_species_access");
    private const string LegacySpecies = "SithPureblood";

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

    private static ResPath LegacyPath(NetUserId user) => new($"/sw_species_access/{user.UserId:D}");

    // Encoding the validated ID keeps it out of the path syntax.
    private static ResPath PathFor(NetUserId user, string species) =>
        new($"/sw_species_access/{user.UserId:D}_{Convert.ToHexString(Encoding.UTF8.GetBytes(species))}");

    public bool IsAllowed(NetUserId user, string species)
    {
        if (!_prototypes.TryIndex<SpeciesPrototype>(species, out var prototype) || prototype.ID != species)
            return false;
        if (!prototype.SWWhitelist)
            return true;
        return _resources.UserData.Exists(PathFor(user, species)) ||
               (species == LegacySpecies && _resources.UserData.Exists(LegacyPath(user)));
    }

    public void SetAllowed(NetUserId user, string species, bool allowed)
    {
        if (!SWSpeciesAccess.RequiresWhitelist(_prototypes, species))
            throw new ArgumentException("Species must be a known restricted prototype.", nameof(species));

        var path = PathFor(user, species);
        if (allowed)
        {
            if (!_resources.UserData.Exists(path))
            {
                using var stream = _resources.UserData.Open(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            }
        }
        else
        {
            // Remove the old marker first so a later failure cannot resurrect access.
            if (species == LegacySpecies && _resources.UserData.Exists(LegacyPath(user)))
                _resources.UserData.Delete(LegacyPath(user));
            if (_resources.UserData.Exists(path))
                _resources.UserData.Delete(path);
        }

        if (_players.TryGetSessionById(user, out var session))
            SendAccess(session);
    }

    public string[] GetAllowed(NetUserId user) =>
        _prototypes.EnumeratePrototypes<SpeciesPrototype>()
            .Where(species => species.SWWhitelist && IsAllowed(user, species.ID))
            .Select(species => species.ID)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToArray();

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.InGame)
            SendAccess(args.Session);
    }

    private void SendAccess(ICommonSession session) =>
        RaiseNetworkEvent(new SWSpeciesAccessEvent(GetAllowed(session.UserId)), session);
}

using Content.Shared.CCVar;
using Content.Shared.Maps;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Utility;

namespace Content.Server._SW.ZLevels;

public sealed class SWZDraftRoundSystem : EntitySystem
{
    [Dependency] private readonly IConfigurationManager _config = default!;
    [Dependency] private readonly SWZDraftSystem _drafts = default!;

    internal sealed record Selection(GameMapPrototype Template, SWZDraftSystem.Revision Revision);
    private Selection? _next;

    internal bool Enabled => _config.GetCVar(SWVars.ZDraftTestRounds) && !_config.GetCVar(CVars.HubAdvertise);

    internal bool TrySchedule(GameMapPrototype template, NetUserId owner, string path)
    {
        if (!Enabled || _drafts.FindNativeSave(owner, new ResPath(path)) is not { } revision)
            return false;

        // Pin the exact immutable revision at scheduling time, not whatever gets saved last.
        _next = new Selection(template, revision);
        return true;
    }

    internal void Clear() => _next = null;

    internal Selection? Take()
    {
        var pending = _next;
        _next = null;
        return Enabled ? pending : null;
    }
}

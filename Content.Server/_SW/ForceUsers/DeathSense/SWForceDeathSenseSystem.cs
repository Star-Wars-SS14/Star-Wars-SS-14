using Content.Server._SW.GlobalWar.Spawning;
using Content.Server.Chat.Managers;
using Content.Shared._SW.TaskSystem;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Shared.Enums;
using Robust.Shared.Player;

namespace Content.Server._SW.ForceUsers.DeathSense;

public sealed partial class SWForceDeathSenseSystem : EntitySystem
{
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private ISharedPlayerManager _players = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWForceDeathSenseComponent, MobStateChangedEvent>(OnMobStateChanged);
    }

    private void OnMobStateChanged(Entity<SWForceDeathSenseComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead || args.OldMobState == MobState.Dead ||
            HasComp<SWGlobalWarEndedLifeComponent>(ent) ||
            !TryComp<SWFactionMemberComponent>(ent, out var faction) || string.IsNullOrWhiteSpace(faction.Faction))
            return;

        var message = Loc.GetString("sw-force-death-sense", ("name", Name(ent)));
        var query = EntityQueryEnumerator<SWForceDeathSenseComponent, SWFactionMemberComponent, MobStateComponent>();
        while (query.MoveNext(out var uid, out _, out var recipientFaction, out var state))
        {
            if (uid == ent.Owner || state.CurrentState == MobState.Dead ||
                state.CurrentState == MobState.Invalid || recipientFaction.Faction != faction.Faction ||
                HasComp<SWGlobalWarEndedLifeComponent>(uid) ||
                !_players.TryGetSessionByEntity(uid, out var session) ||
                session.Status != SessionStatus.InGame || session.AttachedEntity != uid)
                continue;

            _chat.DispatchServerMessage(session, message);
        }
    }
}

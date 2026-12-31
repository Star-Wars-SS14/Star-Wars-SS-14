using System;
using System.Collections.Generic;
using System.Linq;
using Content.Server._SW.Economy.PersonalBank;
using Content.Shared._SW.Pazaak;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._SW.Pazaak;

public sealed partial class SWPazaakSystem : EntitySystem
{
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private IGameTiming _timing = default!;
    private readonly Dictionary<EntityUid, EntityUid> _occupied = new();
    private readonly Random _random = new();

    public override void Initialize()
    {
        base.Initialize();
        Subs.BuiEvents<SWPazaakTableComponent>(SWPazaakUiKey.Key, s => s.Event<SWPazaakCommand>(OnCommand));
        SubscribeLocalEvent<SWPazaakTableComponent, BoundUIOpenedEvent>(OnOpen);
        SubscribeLocalEvent<SWPazaakTableComponent, BoundUIClosedEvent>(OnClose);
        SubscribeLocalEvent<SWPazaakTableComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRestart, before: new[] { typeof(SWPersonalBankSystem) });
    }

    private bool Valid(EntityUid table, EntityUid actor, out EntityUid mind)
    {
        mind = default;
        return !TerminatingOrDeleted(actor) && !HasComp<GhostComponent>(actor) && _mobs.IsAlive(actor) &&
            _ui.IsUiOpen(table, SWPazaakUiKey.Key, actor) && _interaction.InRangeUnobstructed(actor, table) &&
            TryComp<ActorComponent>(actor, out var player) && player.PlayerSession.AttachedEntity == actor &&
            _minds.TryGetMind(player.PlayerSession, out mind, out var mc) && mc.OwnedEntity == actor && mc.VisitingEntity == null;
    }

    private bool Available(EntityUid mind, EntityUid table) => !_occupied.TryGetValue(mind, out var existing) || existing == table;
    private List<int> Deck(SWPazaakTableComponent c, EntityUid mind) => c.Decks.TryGetValue(mind, out var deck) && ValidDeck(c, deck) ? deck : c.DefaultDeck;
    private bool ValidDeck(SWPazaakTableComponent c, List<int> deck) => deck.Count == 10 &&
        deck.All(x => c.Cards.Contains(x) && (x is >= 1 and <= 6 or >= -6 and <= -1 or >= 11 and <= 16)) &&
        deck.GroupBy(x => x).All(g => g.Count() <= c.MaxCopies);

    private void OnOpen(Entity<SWPazaakTableComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (!Equals(args.UiKey, SWPazaakUiKey.Key)) return;
        ent.Comp.Viewers.Add(args.Actor);
        Send(ent.Owner, ent.Comp, args.Actor);
    }

    private void OnClose(Entity<SWPazaakTableComponent> ent, ref BoundUIClosedEvent args)
    {
        if (!Equals(args.UiKey, SWPazaakUiKey.Key)) return;
        ent.Comp.Viewers.Remove(args.Actor);
        ent.Comp.Returned.Remove(args.Actor);
        if (ent.Comp.Phase == SWPazaakPhase.Invite && ent.Comp.Actors[0] == args.Actor)
        {
            Reset(ent.Comp, refund: true);
            Broadcast(ent.Owner, ent.Comp);
        }
        if (ent.Comp.Droid && ent.Comp.Actors[0] == args.Actor)
        {
            Reset(ent.Comp, refund: true);
            Broadcast(ent.Owner, ent.Comp);
        }
        else if (ent.Comp.Actors.Contains(args.Actor)) ent.Comp.Departures.Add(args.Actor);
        ent.Comp.Requests.Remove(args.Actor);
        ent.Comp.DeckUpdates.Remove(args.Actor);
    }

    private void OnShutdown(Entity<SWPazaakTableComponent> ent, ref ComponentShutdown args) => Reset(ent.Comp, refund: true);

    private void OnRestart(RoundRestartCleanupEvent args)
    {
        var query = EntityQueryEnumerator<SWPazaakTableComponent>();
        while (query.MoveNext(out _, out var table)) { Reset(table, refund: true); table.Decks.Clear(); }
        _occupied.Clear();
    }

    private void OnCommand(Entity<SWPazaakTableComponent> ent, ref SWPazaakCommand msg)
    {
        var c = ent.Comp;
        var actor = msg.Actor;
        if (!Valid(ent, actor, out var mind)) return;
        if (HasPendingDeparture(ent, c)) { Send(ent, c, actor, SWPazaakResult.Busy); return; }
        if (msg.Action == SWPazaakAction.Request)
        {
            if (c.Requests.TryGetValue(actor, out var next) && _timing.CurTime < next) return;
            c.Requests[actor] = _timing.CurTime + TimeSpan.FromMilliseconds(250);
            Send(ent, c, actor); return;
        }
        if (msg.Revision != c.Revision) { Send(ent, c, actor, SWPazaakResult.Stale); return; }
        var seat = c.Actors[0] == actor ? 0 : c.Actors[1] == actor ? 1 : -1;
        if (seat >= 0 && c.Minds[seat] != mind) { Send(ent, c, actor, SWPazaakResult.Invalid); return; }
        switch (msg.Action)
        {
            case SWPazaakAction.SelectDeck:
                if (c.DeckUpdates.TryGetValue(actor, out var nextDeck) && _timing.CurTime < nextDeck) { Send(ent, c, actor, SWPazaakResult.Stale); return; }
                c.DeckUpdates[actor] = _timing.CurTime + TimeSpan.FromMilliseconds(250);
                if (seat >= 0 || c.Phase is not (SWPazaakPhase.Lobby or SWPazaakPhase.Invite) || !ValidDeck(c, msg.Deck)) { Send(ent, c, actor, SWPazaakResult.InvalidDeck); return; }
                c.Decks[mind] = new List<int>(msg.Deck);
                Send(ent, c, actor);
                return;
            case SWPazaakAction.Invite:
            case SWPazaakAction.Train:
                if (c.Phase != SWPazaakPhase.Lobby || !Available(mind, ent) || !ValidDeck(c, Deck(c, mind)) ||
                    (msg.Action == SWPazaakAction.Invite && !c.Stakes.Contains(msg.Stake)))
                { Send(ent, c, actor, SWPazaakResult.Busy); return; }
                c.Actors[0] = actor; c.Minds[0] = mind; c.Names[0] = Name(actor);
                c.OfferDeck = new List<int>(Deck(c, mind));
                c.Stake = msg.Action == SWPazaakAction.Train ? 0 : msg.Stake;
                _occupied[mind] = ent;
                if (msg.Action == SWPazaakAction.Train)
                {
                    c.Droid = true;
                    Start(c, c.OfferDeck, c.DefaultDeck);
                }
                else { c.Phase = SWPazaakPhase.Invite; c.Deadline = _timing.CurTime + TimeSpan.FromSeconds(c.TurnSeconds); }
                break;
            case SWPazaakAction.Accept:
                if (c.Phase != SWPazaakPhase.Invite || seat >= 0 || msg.Stake != c.Stake || !Available(mind, ent) ||
                    !ValidDeck(c, Deck(c, mind)) || c.Actors[0] is not { } inviter ||
                    !Valid(ent, inviter, out var inviterMind) || inviterMind != c.Minds[0] || inviterMind == mind)
                { Send(ent, c, actor, SWPazaakResult.Invalid); return; }
                c.Actors[1] = actor; c.Minds[1] = mind; c.Names[1] = Name(actor);
                if (c.Stake > 0 && !Hold(c))
                {
                    var firstProblem = !CanHold(c, 0);
                    var secondProblem = !CanHold(c, 1);
                    c.Actors[1] = null; c.Minds[1] = null; c.Names[1] = "";
                    Send(ent, c, inviter, firstProblem ? HoldFailure(c, 0) : SWPazaakResult.OfferFailed);
                    Send(ent, c, actor, secondProblem ? HoldFailure(c, 1) : SWPazaakResult.OfferFailed); return;
                }
                _occupied[mind] = ent;
                Start(c, c.OfferDeck!, Deck(c, mind));
                break;
            case SWPazaakAction.Cancel:
                if (seat != 0 || c.Phase != SWPazaakPhase.Invite) { Send(ent, c, actor, SWPazaakResult.Invalid); return; }
                Reset(c, refund: true);
                break;
            case SWPazaakAction.PlayCard:
                if (seat < 0 || c.Phase != SWPazaakPhase.Playing || c.Game == null || !c.Game.Play(seat, msg.CardIndex, msg.Sign)) { Send(ent, c, actor, SWPazaakResult.Invalid); return; }
                AfterMove(c);
                break;
            case SWPazaakAction.Next:
            case SWPazaakAction.Stand:
                if (seat < 0 || c.Phase != SWPazaakPhase.Playing || c.Game == null || !c.Game.EndTurn(seat, msg.Action == SWPazaakAction.Stand)) { Send(ent, c, actor, SWPazaakResult.Invalid); return; }
                AfterMove(c);
                break;
            case SWPazaakAction.Surrender:
                if (seat < 0 || c.Phase is not (SWPazaakPhase.Playing or SWPazaakPhase.SetResult)) { Send(ent, c, actor, SWPazaakResult.Invalid); return; }
                Finish(c, 1 - seat, SWPazaakReason.Surrender, seat);
                break;
            case SWPazaakAction.Lobby:
                if (seat < 0 || c.Phase != SWPazaakPhase.MatchResult) { Send(ent, c, actor, SWPazaakResult.Invalid); return; }
                if (c.Droid) { Reset(c, refund: false); break; }
                if (c.Minds[seat] is { } leavingMind) _occupied.Remove(leavingMind);
                c.Actors[seat] = null; c.Minds[seat] = null; c.Returned.Add(actor);
                if (c.Actors[0] == null && c.Actors[1] == null) Reset(c, refund: false);
                break;
            default: Send(ent, c, actor, SWPazaakResult.Invalid); return;
        }
        c.Revision++;
        Broadcast(ent, c);
    }

    private void Start(SWPazaakTableComponent c, List<int> a, List<int> b)
    {
        c.Game = new SWPazaakGame(a, b, _random);
        c.Phase = SWPazaakPhase.Playing;
        AfterMove(c);
    }

    private void AfterMove(SWPazaakTableComponent c)
    {
        if (c.Game == null) return;
        if (c.Game.MatchWinner is { } winner) { Finish(c, winner, c.Game.Reason, c.Game.ReasonSeat); return; }
        if (c.Game.SetFinished) { c.Phase = SWPazaakPhase.SetResult; c.Deadline = _timing.CurTime + TimeSpan.FromSeconds(c.ResultSeconds); return; }
        c.Deadline = _timing.CurTime + TimeSpan.FromSeconds(c.TurnSeconds);
        c.DroidAt = _timing.CurTime + TimeSpan.FromSeconds(c.DroidSeconds);
    }

    private SWPazaakResult HoldFailure(SWPazaakTableComponent c, int seat)
    {
        return c.Minds[seat] is { } mind && TryComp<SWPersonalBankAccountComponent>(mind, out var account) &&
            account.Balance < c.Stake ? SWPazaakResult.InsufficientFunds : SWPazaakResult.AccountUnavailable;
    }

    private bool CanHold(SWPazaakTableComponent c, int seat)
    {
        return c.Stake > 0 && c.Stake <= int.MaxValue / 2 &&
            c.Minds[seat] is { } mind && TryComp<SWPersonalBankAccountComponent>(mind, out var account) &&
            account.Currency == c.Currency && account.ReservedCapacity == 0 && account.Balance >= c.Stake &&
            account.Balance - c.Stake <= int.MaxValue - 2 * c.Stake;
    }

    private bool Hold(SWPazaakTableComponent c)
    {
        if (c.Minds[0] is not { } a || c.Minds[1] is not { } b || a == b || !CanHold(c, 0) || !CanHold(c, 1) ||
            !TryComp<SWPersonalBankAccountComponent>(a, out var first) || !TryComp<SWPersonalBankAccountComponent>(b, out var second))
            return false;
        first.Balance -= c.Stake; second.Balance -= c.Stake;
        first.ReservedCapacity = second.ReservedCapacity = 2 * c.Stake;
        first.Version++; second.Version++; c.Escrow = true;
        return true;
    }

    private void Settle(SWPazaakTableComponent c, int? winner)
    {
        if (!c.Escrow) return;
        c.Escrow = false;
        for (var i = 0; i < 2; i++)
        {
            if (c.Minds[i] is not { } mind || !TryComp<SWPersonalBankAccountComponent>(mind, out var account)) continue;
            account.ReservedCapacity = 0;
            var paid = winner == null ? c.Stake : winner == i ? 2 * c.Stake : 0;
            account.Balance += paid;
            c.StakeSettled[i] = true;
            c.PaidAmounts[i] = paid;
            account.Version++;
        }
    }

    private void Finish(SWPazaakTableComponent c, int winner, SWPazaakReason reason, int? reasonSeat)
    {
        Settle(c, winner);
        c.Winner = winner; c.Reason = reason; c.ReasonSeat = reasonSeat; c.Phase = SWPazaakPhase.MatchResult;
        c.Deadline = _timing.CurTime + TimeSpan.FromSeconds(c.MatchResultSeconds);
    }

    private void Reset(SWPazaakTableComponent c, bool refund)
    {
        if (refund) Settle(c, null);
        foreach (var mind in c.Minds) if (mind is { } m) _occupied.Remove(m);
        c.Actors = new EntityUid?[2]; c.Minds = new EntityUid?[2]; c.Names = new[] { "", "" };
        c.Departures.Clear();
        c.Returned.Clear();
        c.OfferDeck = null; c.Game = null; c.Stake = 0; c.Droid = false; c.Winner = null; c.Reason = SWPazaakReason.None; c.ReasonSeat = null; c.StakeSettled = new bool[2]; c.PaidAmounts = new int[2];
        c.Phase = SWPazaakPhase.Lobby; c.Revision++;
    }

    private void Leave(EntityUid table, SWPazaakTableComponent c, EntityUid actor)
    {
        var seat = c.Actors[0] == actor ? 0 : c.Actors[1] == actor ? 1 : -1;
        if (seat < 0) return;
        if (c.Phase == SWPazaakPhase.Invite) Reset(c, true);
        else if (c.Droid) Reset(c, true);
        else if (c.Phase is SWPazaakPhase.Playing or SWPazaakPhase.SetResult) { Finish(c, 1 - seat, SWPazaakReason.Unavailable, seat); if (c.Minds[seat] is { } mind) _occupied.Remove(mind); c.Actors[seat] = null; c.Minds[seat] = null; c.Revision++; }
        else if (c.Phase == SWPazaakPhase.MatchResult) { if (c.Minds[seat] is { } mind) _occupied.Remove(mind); c.Actors[seat] = null; c.Minds[seat] = null; c.Departures.Remove(actor); }
        if (c.Phase == SWPazaakPhase.MatchResult && c.Actors[0] == null && c.Actors[1] == null) Reset(c, false);
        Broadcast(table, c);
    }

    private bool HasPendingDeparture(EntityUid table, SWPazaakTableComponent c)
    {
        if (c.Droid || c.Phase is not (SWPazaakPhase.Playing or SWPazaakPhase.SetResult))
            return false;
        for (var i = 0; i < 2; i++)
            if (c.Actors[i] is { } actor &&
                (c.Departures.Contains(actor) || !Valid(table, actor, out var mind) || mind != c.Minds[i]))
                return true;
        return false;
    }
    private void ResolveDepartures(EntityUid table, SWPazaakTableComponent c)
    {
        bool Missing(int i) => c.Actors[i] is { } actor &&
            (c.Departures.Contains(actor) || !Valid(table, actor, out var mind) || mind != c.Minds[i]);
        var first = Missing(0);
        var second = Missing(1);
        if (first && second && (c.Phase is SWPazaakPhase.Playing or SWPazaakPhase.SetResult))
        {
            Reset(c, true);
            Broadcast(table, c);
            return;
        }
        if (first && c.Actors[0] is { } a) Leave(table, c, a);
        else if (second && c.Actors[1] is { } b) Leave(table, c, b);
    }
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<SWPazaakTableComponent>();
        while (query.MoveNext(out var uid, out var c))
        {
            ResolveDepartures(uid, c);
            if (c.Phase == SWPazaakPhase.MatchResult && _timing.CurTime >= c.Deadline)
            { Reset(c, false); Broadcast(uid, c); }
            else if (c.Phase == SWPazaakPhase.Invite && _timing.CurTime >= c.Deadline)
            { Reset(c, true); Broadcast(uid, c); }
            else if (c.Phase == SWPazaakPhase.SetResult && _timing.CurTime >= c.Deadline && c.Game != null)
            { c.Game.StartSet(); c.Phase = SWPazaakPhase.Playing; AfterMove(c); c.Revision++; Broadcast(uid, c); }
            else if (c.Phase == SWPazaakPhase.Playing && c.Game != null)
            {
                if (c.Droid && c.Game.Turn == 1 && _timing.CurTime >= c.DroidAt)
                {
                    var bot = c.Game.Seats[1];
                    if (bot.Total > 20 && !c.Game.CardPlayed)
                    {
                        for (var i = 0; i < bot.Hand.Count; i++)
                        {
                            var card = bot.Hand[i]; var value = card >= 11 ? -(card - 10) : card;
                            if (value < 0 && bot.Total + value <= 20) { c.Game.Play(1, i, -1); break; }
                        }
                    }
                    if (!c.Game.SetFinished && c.Game.Turn == 1) c.Game.EndTurn(1, bot.Total >= 17);
                    AfterMove(c); c.Revision++; Broadcast(uid, c);
                }
                else if (_timing.CurTime >= c.Deadline)
                { Finish(c, 1 - c.Game.Turn, SWPazaakReason.Timeout, c.Game.Turn); c.Revision++; Broadcast(uid, c); }
            }

        }
    }

    private void Broadcast(EntityUid table, SWPazaakTableComponent c)
    {
        foreach (var actor in c.Viewers.ToArray()) Send(table, c, actor);
    }

    private void Send(EntityUid table, SWPazaakTableComponent c, EntityUid actor, SWPazaakResult result = SWPazaakResult.None)
    {
        if (!_ui.IsUiOpen(table, SWPazaakUiKey.Key, actor)) return;
        var seat = c.Departures.Contains(actor) ? -1 : c.Actors[0] == actor ? 0 : c.Actors[1] == actor ? 1 : -1;
        var valid = Valid(table, actor, out var mind);
        if (!valid || (seat >= 0 && mind != c.Minds[seat])) seat = -1;
        var deck = valid ? Deck(c, mind) : c.DefaultDeck;
        var reply = new SWPazaakReply { Revision = c.Revision, Phase = c.Returned.Contains(actor) ? SWPazaakPhase.Lobby : c.Phase, Result = result, Stake = c.Stake,
            IsTraining = c.Droid,
            IsParticipant = seat >= 0, IsInviter = seat == 0, MaxCopies = c.MaxCopies, Stakes = new List<int>(c.Stakes), Cards = new List<int>(c.Cards),
            Deck = new List<int>(deck), Player = seat == 1 ? c.Names[1] : c.Names[0],
            Opponent = seat == 1 ? c.Names[0] : c.Names[1],
            RemainingSeconds = Math.Max(0, (int) Math.Ceiling((c.Deadline - _timing.CurTime).TotalSeconds)) };
        if (seat >= 0 && c.Game is { } game)
        {
            var own = game.Seats[seat]; var other = game.Seats[1 - seat];
            reply.IsTurn = c.Phase == SWPazaakPhase.Playing && game.Turn == seat;
            reply.CardPlayed = game.CardPlayed; reply.PlayerStood = own.Stood; reply.OpponentStood = other.Stood;
            reply.PlayerScore = own.Wins; reply.OpponentScore = other.Wins; reply.Hand = new List<int>(own.Hand);
            reply.OpponentHandCount = other.Hand.Count; reply.PlayerBoard = new List<int>(own.Board); reply.OpponentBoard = new List<int>(other.Board);
            reply.PlayerSideCards = new List<bool>(own.SideCards); reply.OpponentSideCards = new List<bool>(other.SideCards);
            if (c.Phase == SWPazaakPhase.SetResult) { reply.Result = game.SetWinner == null ? SWPazaakResult.Draw : game.SetWinner == seat ? SWPazaakResult.Win : SWPazaakResult.Loss; reply.Reason = game.Reason; reply.ReasonByPlayer = game.ReasonSeat == seat; }
            if (c.Phase == SWPazaakPhase.MatchResult) { reply.Result = c.Winner == seat ? SWPazaakResult.Win : SWPazaakResult.Loss; reply.Reason = c.Reason; reply.ReasonByPlayer = c.ReasonSeat == seat; reply.StakeSettled = c.StakeSettled[seat]; reply.PaidAmount = c.PaidAmounts[seat]; reply.NetChange = reply.StakeSettled ? reply.PaidAmount - c.Stake : 0; }
        }
        _ui.ServerSendUiMessage(table, SWPazaakUiKey.Key, reply, actor);
    }
}

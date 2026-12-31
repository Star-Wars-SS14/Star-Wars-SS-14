using System;
using System.Collections.Generic;
using Robust.Shared.Serialization;

namespace Content.Shared._SW.Pazaak;

[Serializable, NetSerializable]
public enum SWPazaakUiKey : byte { Key }

[Serializable, NetSerializable]
public enum SWPazaakAction : byte { Request, SelectDeck, Train, Invite, Accept, Cancel, PlayCard, Next, Stand, Surrender, Lobby }

[Serializable, NetSerializable]
public enum SWPazaakPhase : byte { Lobby, Invite, Playing, SetResult, MatchResult }

[Serializable, NetSerializable]
public enum SWPazaakReason : byte { None, Comparison, Bust, NineCards, Surrender, Timeout, Unavailable }

[Serializable, NetSerializable]
public enum SWPazaakResult : byte { None, Invalid, Busy, Unavailable, InvalidDeck, InsufficientFunds, AccountUnavailable, OfferFailed, Stale, Win, Loss, Draw, Forfeit }

// Card codes: 1..6 positive, -1..-6 negative, 11..16 flexible ±1..6.
[Serializable, NetSerializable]
public sealed class SWPazaakCommand : BoundUserInterfaceMessage
{
    public SWPazaakAction Action;
    public ulong Revision;
    public List<int> Deck = new();
    public int Stake;
    public int CardIndex;
    public int Sign;

    public SWPazaakCommand(SWPazaakAction action, ulong revision = 0)
    {
        Action = action;
        Revision = revision;
    }
}

[Serializable, NetSerializable]
public sealed class SWPazaakReply : BoundUserInterfaceMessage
{
    public ulong Revision;
    public SWPazaakPhase Phase;
    public SWPazaakResult Result;
    public SWPazaakReason Reason;
    public bool ReasonByPlayer;
    public bool StakeSettled;
    public int PaidAmount;
    public int NetChange;
    public string Player = "";
    public string Opponent = "";
    public bool IsTraining;
    public bool IsParticipant;
    public bool IsInviter;
    public int RemainingSeconds;
    public int MaxCopies;
    public bool IsTurn;
    public bool PlayerStood;
    public bool OpponentStood;
    public bool CardPlayed;
    public int PlayerScore;
    public int OpponentScore;
    public int Stake;
    public int OpponentHandCount;
    public List<int> Deck = new();
    public List<int> Hand = new();
    public List<int> PlayerBoard = new();
    public List<int> OpponentBoard = new();
    public List<bool> PlayerSideCards = new();
    public List<bool> OpponentSideCards = new();
    public List<int> Stakes = new();
    public List<int> Cards = new();
}

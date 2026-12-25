using System;
using System.Collections.Generic;
using System.Linq;
using Content.Shared._SW.Pazaak;

namespace Content.Server._SW.Pazaak;

/// <summary>Server-only rules. No hidden information is sent by this object.</summary>
public sealed class SWPazaakGame
{
    public sealed class Seat
    {
        public readonly List<int> Hand = new();
        public readonly List<int> Board = new();
        public readonly List<bool> SideCards = new();
        public bool Stood;
        public int Wins;
        public int Total => Board.Sum();
    }

    public readonly Seat[] Seats = { new(), new() };
    private readonly Random _random;
    private readonly List<int> _draw = new();
    private int _starter;
    public int Turn { get; private set; }
    public bool CardPlayed { get; private set; }
    public bool SetFinished { get; private set; }
    public int? SetWinner { get; private set; }
    public int? MatchWinner { get; private set; }
    public SWPazaakReason Reason { get; private set; }
    public int? ReasonSeat { get; private set; }

    public SWPazaakGame(IReadOnlyList<int> first, IReadOnlyList<int> second, Random random)
    {
        _random = random;
        DealHand(first, Seats[0].Hand);
        DealHand(second, Seats[1].Hand);
        StartSet();
    }

    private void Shuffle<T>(IList<T> list)
    {
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = _random.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    private void DealHand(IReadOnlyList<int> deck, List<int> hand)
    {
        var cards = deck.ToList();
        Shuffle(cards);
        hand.AddRange(cards.Take(4));
    }

    public void StartSet()
    {
        if (MatchWinner != null)
            return;
        foreach (var seat in Seats)
        {
            seat.Board.Clear();
            seat.SideCards.Clear();
            seat.Stood = false;
        }
        _draw.Clear();
        for (var number = 1; number <= 10; number++)
            for (var i = 0; i < 4; i++)
                _draw.Add(number);
        Shuffle(_draw);
        Turn = _starter;
        _starter = 1 - _starter;
        SetFinished = false;
        SetWinner = null;
        Reason = SWPazaakReason.None;
        ReasonSeat = null;
        BeginTurn();
    }

    private void BeginTurn()
    {
        CardPlayed = false;
        var card = _draw[^1];
        _draw.RemoveAt(_draw.Count - 1);
        Seats[Turn].Board.Add(card);
        Seats[Turn].SideCards.Add(false);
        if (Seats[Turn].Total == 20 || (Seats[Turn].Board.Count >= 9 && Seats[Turn].Total <= 20))
            EndTurn(Turn, true);
    }

    public bool Play(int seat, int index, int sign)
    {
        if (SetFinished || seat != Turn || CardPlayed || index < 0 || index >= Seats[seat].Hand.Count)
            return false;
        var code = Seats[seat].Hand[index];
        if (Math.Abs(code) is >= 11 and <= 16)
        {
            if (sign != 1 && sign != -1)
                return false;
            code = (code - 10) * sign;
        }
        Seats[seat].Hand.RemoveAt(index);
        Seats[seat].Board.Add(code);
        Seats[seat].SideCards.Add(true);
        CardPlayed = true;
        if (Seats[seat].Total == 20 || (Seats[seat].Board.Count >= 9 && Seats[seat].Total <= 20))
            EndTurn(seat, true);
        return true;
    }

    public bool EndTurn(int seat, bool stand)
    {
        if (SetFinished || seat != Turn)
            return false;
        var current = Seats[seat];
        if (current.Total > 20)
        {
            FinishSet(1 - seat, SWPazaakReason.Bust, seat);
            return true;
        }
        if (current.Board.Count >= 9)
        {
            FinishSet(seat, SWPazaakReason.NineCards, seat);
            return true;
        }
        current.Stood |= stand || current.Total == 20;
        var other = Seats[1 - seat];
        if (current.Stood && other.Stood)
        {
            FinishSet(current.Total == other.Total ? null : current.Total > other.Total ? seat : 1 - seat, SWPazaakReason.Comparison, null);
            return true;
        }
        Turn = other.Stood ? seat : 1 - seat;
        BeginTurn();
        return true;
    }

    private void FinishSet(int? winner, SWPazaakReason reason, int? reasonSeat)
    {
        SetFinished = true;
        Reason = reason;
        ReasonSeat = reasonSeat;
        SetWinner = winner;
        if (winner is { } seat && ++Seats[seat].Wins >= 3)
            MatchWinner = seat;
    }
}

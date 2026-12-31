using System;
using System.Collections.Generic;
using Content.Shared._SW.Pazaak;
using Content.Shared._SW.Economy.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.Pazaak;

[RegisterComponent]
public sealed partial class SWPazaakTableComponent : Component
{
    [DataField] public List<int> Stakes = new();
    [DataField] public ProtoId<SWCurrencyPrototype> Currency = "SWEmpireCreditCurrency";
    [DataField] public List<int> Cards = new();
    [DataField] public List<int> DefaultDeck = new();
    [DataField] public int MaxCopies = 2;
    [DataField] public float TurnSeconds = 90;
    [DataField] public float ResultSeconds = 3;
    [DataField] public float MatchResultSeconds = 12;
    [DataField] public float DroidSeconds = 1;
    public readonly HashSet<EntityUid> Viewers = new();
    public readonly HashSet<EntityUid> Departures = new();
    public readonly HashSet<EntityUid> Returned = new();
    public readonly Dictionary<EntityUid, TimeSpan> Requests = new();
    public readonly Dictionary<EntityUid, TimeSpan> DeckUpdates = new();
    public readonly Dictionary<EntityUid, List<int>> Decks = new();
    public EntityUid?[] Actors = new EntityUid?[2];
    public EntityUid?[] Minds = new EntityUid?[2];
    public string[] Names = { "", "" };
    public List<int>? OfferDeck;
    public int Stake;
    public ulong Revision;
    public SWPazaakPhase Phase;
    public SWPazaakGame? Game;
    public TimeSpan Deadline;
    public TimeSpan DroidAt;
    public TimeSpan NextTick;
    public bool Escrow;
    public bool Droid;
    public int? Winner;
    public SWPazaakReason Reason;
    public int? ReasonSeat;
    public bool[] StakeSettled = new bool[2];
    public int[] PaidAmounts = new int[2];
}

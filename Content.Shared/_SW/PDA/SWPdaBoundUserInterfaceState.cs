using Content.Shared._SW.Economy;
using Content.Shared._SW.QuestBoard;
using Robust.Shared.Serialization;

namespace Content.Shared._SW.PDA;

[Serializable, NetSerializable]
public sealed class SWPdaBoundUserInterfaceState : BoundUserInterfaceState
{
    public bool FlashlightEnabled;
    public bool HasBankCard;
    /// <summary>
    /// Revision of the bank card slot contents this state describes.
    /// Matches <see cref="SWPdaBankBalanceMessage.BankCardRevision"/>.
    /// </summary>
    public uint BankCardRevision;
    public SWPdaIdInfoText IdInfo = new();
    public string? StationName;
    public string FactionName = string.Empty;
    public string FactionId = string.Empty;
    public string FactionStyleId = string.Empty;
    public string FactionColor = "#ffffff";
    public string FactionSilkColor = "#ffffff";
    public string ChassisColor = "#2b3138";
    public List<SWSpireMonitorRowData> SpireRows = new();
    public List<SWQuestRecord> Quests = new();
    public List<string> PropagandaLines = new();
    /// <summary>
    /// Time elapsed since round start on the server at the moment the state was pushed.
    /// Client adds local real time delta for smooth seconds between updates.
    /// </summary>
    public TimeSpan RoundElapsed;
}

[Serializable, NetSerializable]
public sealed class SWPdaIdInfoText
{
    public bool HasIdCard;
    public string? ActualOwnerName;
    public string? IdOwner;
    public string? JobTitle;
    public string? JobIcon;
    public string? StationAlertLevel;
    public string StationAlertColor = "#ffffff";
    /// <summary>
    /// Faction name of the ID card itself (resolved from PresetIdCard.JobName via
    /// SWFactionComponent.RelatedJobs). Null when no faction data is available —
    /// client falls back to the PDA chassis faction.
    /// </summary>
    public string? CardFactionName;
    /// <summary>
    /// Accent colour of the ID card's faction, used to paint the dossier row.
    /// </summary>
    public string CardFactionColor = "#ffffff";
    /// <summary>
    /// True when the inserted card belongs to a different faction than the PDA chassis.
    /// </summary>
    public bool CardFactionMismatch;
}

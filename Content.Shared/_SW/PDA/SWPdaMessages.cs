using Robust.Shared.Serialization;

namespace Content.Shared._SW.PDA;

[Serializable, NetSerializable]
public sealed class SWPdaToggleFlashlightMessage : BoundUserInterfaceMessage { }

[Serializable, NetSerializable]
public sealed class SWPdaEjectBankCardMessage : BoundUserInterfaceMessage { }

[Serializable, NetSerializable]
public sealed class SWPdaEjectIdCardMessage : BoundUserInterfaceMessage { }

/// <summary>
/// Sent only to actors with the PDA UI open so the bank balance is never part of the replicated UI state.
/// </summary>
[Serializable, NetSerializable]
public sealed class SWPdaBankBalanceMessage : BoundUserInterfaceMessage
{
    public bool HasBankCard;
    public int Balance;
    public string CurrencyShortName;

    public SWPdaBankBalanceMessage(bool hasBankCard, int balance, string currencyShortName)
    {
        HasBankCard = hasBankCard;
        Balance = balance;
        CurrencyShortName = currencyShortName;
    }
}

[Serializable, NetSerializable]
public sealed class SWPdaUiBeepMessage : BoundUserInterfaceMessage { }

[Serializable, NetSerializable]
public sealed class SWPdaTakeQuestMessage : BoundUserInterfaceMessage
{
    public int QuestId;
}

[Serializable, NetSerializable]
public sealed class SWPdaLeaveQuestMessage : BoundUserInterfaceMessage
{
    public int QuestId;
}

[Serializable, NetSerializable]
public sealed class SWPdaCompleteQuestMessage : BoundUserInterfaceMessage
{
    public int QuestId;
}

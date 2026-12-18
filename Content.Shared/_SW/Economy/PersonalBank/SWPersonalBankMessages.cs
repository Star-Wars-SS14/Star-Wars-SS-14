using Robust.Shared.Serialization;

namespace Content.Shared._SW.Economy.PersonalBank;

[Serializable, NetSerializable]
public enum SWPersonalBankUiKey : byte { Key }

[Serializable, NetSerializable]
public sealed class SWPersonalBankRequestBalance : BoundUserInterfaceMessage { }

[Serializable, NetSerializable]
public sealed class SWPersonalBankDeposit(ulong version, NetEntity card) : BoundUserInterfaceMessage
{
    public ulong Version = version;
    public NetEntity Card = card;
}

[Serializable, NetSerializable]
public sealed class SWPersonalBankWithdraw(int amount, ulong version, NetEntity card) : BoundUserInterfaceMessage
{
    public int Amount = amount;
    public ulong Version = version;
    public NetEntity Card = card;
}

[Serializable, NetSerializable]
public enum SWPersonalBankResult : byte { Ready, Deposited, Withdrawn, InvalidDeposit, InvalidAmount, Unavailable, NoCard, CardChanged }

[Serializable, NetSerializable]
public sealed class SWPersonalBankReply : BoundUserInterfaceMessage
{
    public int Balance;
    public SWPersonalBankResult Result;
    public ulong Version;
    public NetEntity Card;
    public string Holder;

    public SWPersonalBankReply(int balance, SWPersonalBankResult result, ulong version, NetEntity card = default, string holder = "")
    {
        Balance = balance;
        Result = result;
        Version = version;
        Card = card;
        Holder = holder;
    }
}

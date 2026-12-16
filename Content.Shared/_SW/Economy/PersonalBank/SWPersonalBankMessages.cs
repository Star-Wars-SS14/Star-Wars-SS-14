using Robust.Shared.Serialization;

namespace Content.Shared._SW.Economy.PersonalBank;

[Serializable, NetSerializable]
public enum SWPersonalBankUiKey : byte { Key }

[Serializable, NetSerializable]
public sealed class SWPersonalBankRequestBalance : BoundUserInterfaceMessage { }

[Serializable, NetSerializable]
public sealed class SWPersonalBankDeposit(ulong version) : BoundUserInterfaceMessage
{
    public ulong Version = version;
}

[Serializable, NetSerializable]
public sealed class SWPersonalBankWithdraw(int amount, ulong version) : BoundUserInterfaceMessage
{
    public int Amount = amount;
    public ulong Version = version;
}

[Serializable, NetSerializable]
public enum SWPersonalBankResult : byte { Ready, Deposited, Withdrawn, InvalidDeposit, InvalidAmount, Unavailable }

[Serializable, NetSerializable]
public sealed class SWPersonalBankReply : BoundUserInterfaceMessage
{
    public int Balance;
    public SWPersonalBankResult Result;
    public ulong Version;
    public SWPersonalBankReply(int balance, SWPersonalBankResult result, ulong version)
    {
        Balance = balance;
        Result = result;
        Version = version;
    }
}

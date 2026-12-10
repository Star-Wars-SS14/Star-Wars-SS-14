using Robust.Shared.Serialization;

namespace Content.Shared._SW.Economy.PersonalBank;

[Serializable, NetSerializable]
public enum SWPersonalBankUiKey : byte { Key }

[Serializable, NetSerializable]
public sealed class SWPersonalBankOpen : BoundUserInterfaceMessage
{
    public Guid Subscription;
    public SWPersonalBankOpen(Guid subscription) => Subscription = subscription;
}

[Serializable, NetSerializable]
public sealed class SWPersonalBankDeposit : BoundUserInterfaceMessage
{
    public Guid Subscription;
    public int Sequence;
    public SWPersonalBankDeposit(Guid subscription, int sequence)
    {
        Subscription = subscription;
        Sequence = sequence;
    }
}

[Serializable, NetSerializable]
public sealed class SWPersonalBankWithdraw : BoundUserInterfaceMessage
{
    public int Amount;
    public Guid Subscription;
    public int Sequence;
    public SWPersonalBankWithdraw(int amount, Guid subscription, int sequence)
    {
        Amount = amount;
        Subscription = subscription;
        Sequence = sequence;
    }
}

[Serializable, NetSerializable]
public enum SWPersonalBankResult : byte { Ready, Deposited, Withdrawn, InvalidDeposit, InvalidAmount, Unavailable }

[Serializable, NetSerializable]
public sealed class SWPersonalBankReply : BoundUserInterfaceMessage
{
    public int Balance;
    public SWPersonalBankResult Result;
    public Guid Subscription;
    public SWPersonalBankReply(int balance, SWPersonalBankResult result, Guid subscription)
    {
        Balance = balance;
        Result = result;
        Subscription = subscription;
    }
}

using Content.Shared._SW.Economy.PersonalBank;
using Robust.Client.UserInterface;

namespace Content.Client._SW.Economy.UI.PersonalBank;

public sealed class SWPersonalBankBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private SWPersonalBankMenu? _menu;
    private Guid _subscription;
    private int _sequence;

    protected override void Open()
    {
        if (IsOpened)
            return;

        base.Open();
        _subscription = Guid.NewGuid();
        _menu = this.CreateWindow<SWPersonalBankMenu>();
        _sequence = 0;
        _menu.Deposit += () =>
        {
            if (_sequence < int.MaxValue)
                SendPredictedMessage(new SWPersonalBankDeposit(_subscription, ++_sequence));
        };
        _menu.Withdraw += amount =>
        {
            if (_sequence < int.MaxValue)
                SendPredictedMessage(new SWPersonalBankWithdraw(amount, _subscription, ++_sequence));
        };
        SendPredictedMessage(new SWPersonalBankOpen(_subscription));
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (IsOpened && message is SWPersonalBankReply reply && reply.Subscription == _subscription)
            _menu?.ShowReply(reply);
    }
}

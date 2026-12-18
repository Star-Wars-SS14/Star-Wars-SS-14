using Content.Shared._SW.Economy.PersonalBank;
using Robust.Client.UserInterface;

namespace Content.Client._SW.Economy.UI.PersonalBank;

public sealed class SWPersonalBankBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private SWPersonalBankMenu? _menu;
    private ulong _version;
    private NetEntity _card;

    protected override void Open()
    {
        if (IsOpened)
            return;

        base.Open();
        _menu = this.CreateWindow<SWPersonalBankMenu>();
        _menu.Refresh += () => SendMessage(new SWPersonalBankRequestBalance());
        _menu.Deposit += () =>
        {
            _menu.SetPending();
            SendMessage(new SWPersonalBankDeposit(_version, _card));
        };
        _menu.Withdraw += amount =>
        {
            _menu.SetPending();
            SendMessage(new SWPersonalBankWithdraw(amount, _version, _card));
        };
        SendMessage(new SWPersonalBankRequestBalance());
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (IsOpened && message is SWPersonalBankReply reply)
        {
            _version = reply.Version;
            _card = reply.Card;
            _menu?.ShowReply(reply);
        }
    }
}

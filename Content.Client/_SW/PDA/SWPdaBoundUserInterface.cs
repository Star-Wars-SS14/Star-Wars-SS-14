using System.Numerics;
using Content.Client._SW.UserInterface;
using Content.Shared._SW.PDA;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._SW.PDA;

[UsedImplicitly]
public sealed class SWPdaBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private SWPdaMenu? _menu;

    private SWPdaBankBalanceMessage? _pendingBankBalance;

    public SWPdaBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        if (_menu == null)
            CreateMenu();
    }

    private void CreateMenu()
    {
        _menu = this.CreateWindowCenteredLeft<SWPdaMenu>();
        // SW: the 980px minimum ran off the left edge at 200% UI scale; fit the window to the screen.
        SWWindowFit.Fit(_menu, new Vector2(0.25f, 0.5f));

        _menu.OnFlashlightToggle += () => SendMessage(new SWPdaToggleFlashlightMessage());
        _menu.OnEjectBankCard += () => SendMessage(new SWPdaEjectBankCardMessage());
        _menu.OnEjectIdCard += () => SendMessage(new SWPdaEjectIdCardMessage());
        _menu.OnBeep += () => SendMessage(new SWPdaUiBeepMessage());
        _menu.OnTakeQuest += id => SendMessage(new SWPdaTakeQuestMessage { QuestId = id });
        _menu.OnLeaveQuest += id => SendMessage(new SWPdaLeaveQuestMessage { QuestId = id });
        _menu.OnCompleteQuest += id => SendMessage(new SWPdaCompleteQuestMessage { QuestId = id });

        if (_pendingBankBalance != null)
            _menu.UpdateBankBalance(_pendingBankBalance);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (_menu == null || state is not SWPdaBoundUserInterfaceState swState)
            return;

        _menu.UpdateState(swState);
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);

        if (message is not SWPdaBankBalanceMessage bankBalance)
            return;

        _pendingBankBalance = bankBalance;
        _menu?.UpdateBankBalance(bankBalance);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        // SW: window may already be disposed when the UI tears down; Orphan()
        // on a disposed control throws DebugAssertException.
        if (!disposing)
            return;

        _pendingBankBalance = null;
        if (_menu == null || _menu.Disposed)
            return;

        _menu.Close();
        _menu = null;
    }
}

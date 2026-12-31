using Content.Shared._SW.Pazaak;
using Robust.Client.UserInterface;

namespace Content.Client._SW.Pazaak;

public sealed class SWPazaakBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private SWPazaakWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<SWPazaakWindow>();
        _window.Command += SendMessage;
        SendMessage(new SWPazaakCommand(SWPazaakAction.Request));
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is SWPazaakReply reply && IsOpened)
            _window?.ShowReply(reply);
    }
}

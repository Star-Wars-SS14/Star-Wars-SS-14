using Content.Shared._SW.Holocomm;
using Content.Client._SW.UserInterface;
using Robust.Client.UserInterface;

namespace Content.Client._SW.Holocomm;

public sealed class SWHolocommBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private SWHolocommWindow? _window;
    private Guid _sessionId;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<SWHolocommWindow>();
        _window.Requested += (op, channel, number, expected) => SendMessage(new SWHolocommRequest(op, channel, number, expected, _sessionId));
        SWWindowFit.Fit(_window);
        SendMessage(new SWHolocommRequest(SWHolocommOp.Refresh));
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (IsOpened && message is SWHolocommState state)
        {
            _sessionId = state.SessionId;
            _window?.UpdateState(state);
        }
    }
}

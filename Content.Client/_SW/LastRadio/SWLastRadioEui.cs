using Content.Client.Eui;
using Content.Shared._SW.LastRadio;
using Content.Shared.Eui;
using JetBrains.Annotations;

namespace Content.Client._SW.LastRadio;

[UsedImplicitly]
public sealed class SWLastRadioEui : BaseEui
{
    private readonly SWLastRadioWindow _window = new();
    public SWLastRadioEui()
    {
        _window.OnClose += SendClosedMessage;
        _window.OnSend += (channel, text) => SendMessage(new SWLastRadioEuiMsg.Send(channel, text));
    }
    public override void Opened() { base.Opened(); _window.OpenCentered(); }
    public override void Closed() { base.Closed(); _window.OnClose -= SendClosedMessage; _window.Close(); }
    private void SendClosedMessage() => SendMessage(new CloseEuiMessage());
    public override void HandleState(EuiStateBase state)
    {
        if (state is SWLastRadioEuiState radio)
            _window.SetChannels(radio.Names);
    }
    public override void HandleMessage(EuiMessageBase msg)
    {
        if (msg is SWLastRadioEuiMsg.Feedback feedback)
            _window.SetFeedback(feedback.Text);
    }
}

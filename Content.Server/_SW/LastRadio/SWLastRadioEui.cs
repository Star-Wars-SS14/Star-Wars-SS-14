using Content.Server.EUI;
using Content.Shared._SW.LastRadio;
using Content.Shared.Eui;

namespace Content.Server._SW.LastRadio;

public sealed class SWLastRadioEui(SWLastRadioSystem system, EntityUid source, EntityUid headset,
    EntityUid action, string[] channels, List<string> names, int[]? frequencies = null) : BaseEui
{
    public readonly EntityUid Source = source;
    public readonly EntityUid Headset = headset;
    public readonly EntityUid Action = action;
    public readonly string[] Channels = channels;
    public readonly int[]? Frequencies = frequencies;
    public override void Opened() { base.Opened(); StateDirty(); }
    public override void Closed() { base.Closed(); system.Forget(this); }
    public override EuiStateBase GetNewState() => new SWLastRadioEuiState(names);
    public override void HandleMessage(EuiMessageBase msg)
    {
        if (msg is not SWLastRadioEuiMsg.Send send)
        {
            base.HandleMessage(msg);
            return;
        }
        var error = system.Send(this, send.Channel, send.Message);
        if (error != null && !IsShutDown)
            SendMessage(new SWLastRadioEuiMsg.Feedback(error));
    }
}

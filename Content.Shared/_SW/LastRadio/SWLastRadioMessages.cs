using Content.Shared.Actions;
using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared._SW.LastRadio;

public static class SWLastRadioDefaults
{
    public const int MaxMessageLength = 35;
}

public sealed partial class SWLastRadioActionEvent : InstantActionEvent;

[Serializable, NetSerializable]
public sealed class SWLastRadioEuiState(List<string> names) : EuiStateBase
{
    public List<string> Names = names;
}

public static class SWLastRadioEuiMsg
{
    [Serializable, NetSerializable]
    public sealed class Send(int channel, string message) : EuiMessageBase
    {
        public int Channel = channel;
        public string Message = message;
    }

    [Serializable, NetSerializable]
    public sealed class Feedback(string text) : EuiMessageBase
    {
        public string Text = text;
    }
}

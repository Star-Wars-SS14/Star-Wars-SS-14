using Content.Shared.Eui;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Serialization;

namespace Content.Shared._SW.Administration;

public static class SWSubtleMessageDefaults
{
    public const float MinRadius = 1f;
    public const float MaxRadius = 50f;
    public const float DefaultRadius = 10f;
}

public static class SWSubtleMessageHelper
{
    /// <summary>
    /// Trims both messages and copies the filled one into the empty one, so that
    /// chat and popup always show something. Returns false if both are empty.
    /// </summary>
    public static bool TryNormalizeMessages(string? chatMessage, string? popupMessage, out string chat, out string popup)
    {
        chat = chatMessage?.Trim() ?? string.Empty;
        popup = popupMessage?.Trim() ?? string.Empty;

        if (chat.Length == 0)
        {
            if (popup.Length == 0)
                return false;

            chat = popup;
        }
        else if (popup.Length == 0)
        {
            popup = chat;
        }

        return true;
    }
}

[Serializable, NetSerializable]
public sealed class SWSubtleMessageEuiState : EuiStateBase;

public static class SWSubtleMessageEuiMsg
{
    [Serializable, NetSerializable]
    public sealed class SendInRadius(string chatMessage, string popupMessage, string speakerName, Color color, float radius) : EuiMessageBase
    {
        public string ChatMessage = chatMessage;
        public string PopupMessage = popupMessage;
        public string SpeakerName = speakerName;
        public Color Color = color;
        public float Radius = radius;
    }

    [Serializable, NetSerializable]
    public sealed class SendToPlayer(string chatMessage, string popupMessage, string speakerName, Color color, NetEntity target) : EuiMessageBase
    {
        public string ChatMessage = chatMessage;
        public string PopupMessage = popupMessage;
        public string SpeakerName = speakerName;
        public Color Color = color;
        public NetEntity Target = target;
    }

    [Serializable, NetSerializable]
    public sealed class Feedback(string text, bool success) : EuiMessageBase
    {
        public string Text = text;
        public bool Success = success;
    }
}

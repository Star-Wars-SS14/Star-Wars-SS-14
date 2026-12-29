using Content.Server.EUI;
using Content.Shared._SW.Administration;
using Content.Shared.Eui;
using Content.Shared.IdentityManagement;
using Robust.Shared.Player;

namespace Content.Server._SW.Administration;

public sealed partial class SWSubtleMessageEui : BaseEui
{
    [Dependency] private IEntityManager _entityManager = default!;

    private readonly SWSubtleMessageSystem _subtle;
    private readonly EntityUid _sourceEntity;

    public EntityUid SourceEntity => _sourceEntity;

    public SWSubtleMessageEui(SWSubtleMessageSystem subtle, EntityUid sourceEntity)
    {
        IoCManager.InjectDependencies(this);
        _subtle = subtle;
        _sourceEntity = sourceEntity;
    }

    public override void Opened()
    {
        base.Opened();
        StateDirty();
    }

    public override void Closed()
    {
        base.Closed();
        _subtle.ForgetEui(Player);
    }

    public override EuiStateBase GetNewState()
    {
        return new SWSubtleMessageEuiState();
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        if (msg is CloseEuiMessage)
        {
            base.HandleMessage(msg);
            return;
        }

        if (!_subtle.IsValidSource(Player, _sourceEntity))
        {
            Close();
            return;
        }

        switch (msg)
        {
            case SWSubtleMessageEuiMsg.SendInRadius send:
                HandleSendInRadius(send);
                break;
            case SWSubtleMessageEuiMsg.SendToPlayer sendToPlayer:
                HandleSendToPlayer(sendToPlayer);
                break;
        }
    }

    private void HandleSendInRadius(SWSubtleMessageEuiMsg.SendInRadius send)
    {
        if (!SWSubtleMessageHelper.TryNormalizeMessages(send.ChatMessage, send.PopupMessage, out var chat, out var popup))
        {
            SendMessage(new SWSubtleMessageEuiMsg.Feedback(Loc.GetString("sw-subtle-message-ui-empty"), false));
            return;
        }

        var count = _subtle.SendToRadius(Player, _sourceEntity, chat, popup, send.SpeakerName, send.Color, send.Radius);
        if (count == 0)
        {
            SendMessage(new SWSubtleMessageEuiMsg.Feedback(Loc.GetString("sw-subtle-message-ui-no-recipients"), false));
            return;
        }

        SendMessage(new SWSubtleMessageEuiMsg.Feedback(Loc.GetString("sw-subtle-message-ui-sent-radius", ("count", count)), true));
    }

    private void HandleSendToPlayer(SWSubtleMessageEuiMsg.SendToPlayer send)
    {
        if (!SWSubtleMessageHelper.TryNormalizeMessages(send.ChatMessage, send.PopupMessage, out var chat, out var popup))
        {
            SendMessage(new SWSubtleMessageEuiMsg.Feedback(Loc.GetString("sw-subtle-message-ui-empty"), false));
            return;
        }

        if (!_entityManager.TryGetEntity(send.Target, out var targetEntity) ||
            !_entityManager.HasComponent<ActorComponent>(targetEntity.Value))
        {
            SendMessage(new SWSubtleMessageEuiMsg.Feedback(Loc.GetString("sw-subtle-message-ui-player-not-found"), false));
            return;
        }

        if (!_subtle.SendToPlayer(Player, _sourceEntity, targetEntity.Value, chat, popup, send.SpeakerName, send.Color))
        {
            SendMessage(new SWSubtleMessageEuiMsg.Feedback(Loc.GetString("sw-subtle-message-ui-player-unavailable"), false));
            return;
        }

        var targetName = Identity.Name(targetEntity.Value, _entityManager);
        SendMessage(new SWSubtleMessageEuiMsg.Feedback(Loc.GetString("sw-subtle-message-ui-sent-player", ("player", targetName)), true));
    }
}

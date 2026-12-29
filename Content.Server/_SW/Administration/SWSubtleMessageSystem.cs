using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.EUI;
using Content.Shared._SW.Administration;
using Content.Shared.Actions;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Popups;
using Robust.Server.Player;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._SW.Administration;

/// <summary>
/// Handles the admin ghost subtle message action and delivers configured subtle messages to players.
/// </summary>
public sealed partial class SWSubtleMessageSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private IAdminManager _adminManager = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private EuiManager _euiManager = default!;
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly Dictionary<ICommonSession, SWSubtleMessageEui> _openEuis = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SWAdminSubtleMessageComponent, ComponentInit>(OnComponentInit);
        SubscribeLocalEvent<SWAdminSubtleMessageComponent, ComponentShutdown>(OnComponentShutdown);
        SubscribeLocalEvent<SWAdminSubtleMessageComponent, SWSubtleMessageActionEvent>(OnSubtleMessageAction);
        SubscribeLocalEvent<PlayerDetachedEvent>(OnPlayerDetached);
    }

    private void OnComponentInit(Entity<SWAdminSubtleMessageComponent> ent, ref ComponentInit args)
    {
        _actions.AddAction(ent.Owner, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnComponentShutdown(Entity<SWAdminSubtleMessageComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);

        foreach (var (_, eui) in _openEuis.ToArray())
        {
            if (eui.SourceEntity == ent.Owner)
                eui.Close();
        }
    }

    private void OnPlayerDetached(PlayerDetachedEvent args)
    {
        if (_openEuis.TryGetValue(args.Player, out var eui))
            eui.Close();
    }

    private void OnSubtleMessageAction(Entity<SWAdminSubtleMessageComponent> ent, ref SWSubtleMessageActionEvent args)
    {
        args.Handled = true;

        if (!TryComp<ActorComponent>(args.Performer, out var actor))
            return;

        var session = actor.PlayerSession;
        if (!_adminManager.IsAdmin(session))
            return;

        if (_openEuis.TryGetValue(session, out var existing))
            existing.Close();

        var eui = new SWSubtleMessageEui(this, args.Performer);
        _openEuis[session] = eui;
        _euiManager.OpenEui(eui, session);
    }

    internal void ForgetEui(ICommonSession session)
    {
        _openEuis.Remove(session);
    }

    /// <summary>
    /// Checks that the session is still an admin attached to the admin ghost that opened the menu.
    /// </summary>
    internal bool IsValidSource(ICommonSession source, EntityUid sourceEntity)
    {
        return _adminManager.IsAdmin(source) &&
               source.AttachedEntity == sourceEntity &&
               EntityManager.EntityExists(sourceEntity) &&
               HasComp<SWAdminSubtleMessageComponent>(sourceEntity);
    }

    /// <summary>
    /// Sends a subtle message to all players in the radius around the sender's entity.
    /// </summary>
    /// <returns>The number of players that received the message.</returns>
    public int SendToRadius(ICommonSession source, EntityUid sourceEntity, string chatMessage, string popupMessage, string speakerName, Color color, float radius)
    {
        if (!IsValidSource(source, sourceEntity))
            return 0;

        if (!SWSubtleMessageHelper.TryNormalizeMessages(chatMessage, popupMessage, out var chat, out var popup))
            return 0;

        if (!float.IsFinite(radius))
            return 0;

        radius = Math.Clamp(radius, SWSubtleMessageDefaults.MinRadius, SWSubtleMessageDefaults.MaxRadius);
        var sourceCoords = _transform.GetMapCoordinates(sourceEntity);
        var sent = 0;

        foreach (var session in _playerManager.Sessions)
        {
            if (session == source || session.AttachedEntity is not { Valid: true } targetEntity)
                continue;

            var targetCoords = _transform.GetMapCoordinates(targetEntity);
            if (targetCoords.MapId != sourceCoords.MapId)
                continue;

            if ((targetCoords.Position - sourceCoords.Position).Length() > radius)
                continue;

            SendToTarget(source, session, targetEntity, chat, popup, speakerName, color);
            sent++;
        }

        return sent;
    }

    /// <summary>
    /// Sends a subtle message to the player controlling the specified entity.
    /// </summary>
    public bool SendToPlayer(ICommonSession source, EntityUid sourceEntity, EntityUid targetEntity, string chatMessage, string popupMessage, string speakerName, Color color)
    {
        if (!IsValidSource(source, sourceEntity))
            return false;

        if (targetEntity == sourceEntity)
            return false;

        if (!TryComp<ActorComponent>(targetEntity, out var targetActor))
            return false;

        var target = targetActor.PlayerSession;
        if (target == source || target.AttachedEntity != targetEntity)
            return false;

        if (!SWSubtleMessageHelper.TryNormalizeMessages(chatMessage, popupMessage, out var chat, out var popup))
            return false;

        SendToTarget(source, target, targetEntity, chat, popup, speakerName, color);
        return true;
    }

    private void SendToTarget(ICommonSession source, ICommonSession target, EntityUid targetEntity, string chat, string popup, string speakerName, Color color)
    {
        color = color.WithAlpha(1f);
        speakerName = speakerName.Trim();

        var wrapped = speakerName.Length > 0
            ? $"{FormattedMessage.EscapeText(speakerName)}: {FormattedMessage.EscapeText(chat)}"
            : FormattedMessage.EscapeText(chat);

        _popup.PopupEntity(popup, targetEntity, target, PopupType.Large, color);
        _chat.ChatMessageToOne(ChatChannel.Local, chat, wrapped, EntityUid.Invalid, false, target.Channel, colorOverride: color);

        var logMessage = chat == popup ? chat : $"{popup} \"{chat}\"";
        if (speakerName.Length > 0)
            logMessage = $"{speakerName}: {logMessage}";

        _adminLog.Add(LogType.AdminMessage, LogImpact.Low,
            $"{ToPrettyString(targetEntity):player} received subtle message from {source.Name}: {logMessage}");
    }
}

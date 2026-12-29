using Content.Client.Construction;
using Content.Client.Eui;
using Content.Client.Interaction;
using Content.Client.UserInterface.Systems.Actions;
using Content.Shared._SW.Administration;
using Content.Shared.Eui;
using JetBrains.Annotations;
using Robust.Shared.Input;
using Robust.Shared.Input.Binding;
using Robust.Shared.Timing;
using static Robust.Shared.Input.Binding.PointerInputCmdHandler;

namespace Content.Client._SW.Administration;

[UsedImplicitly]
public sealed partial class SWSubtleMessageEui : BaseEui
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IEntityManager _entityManager = default!;

    private readonly SWSubtleMessageWindow _window;
    private bool _selectingTarget;

    public SWSubtleMessageEui()
    {
        _window = new SWSubtleMessageWindow();
        _window.OnClose += SendClosedMessage;
        _window.OnSendInRadius += OnSendInRadius;
        _window.OnRequestTargetSelection += ToggleTargetSelection;

        CommandBinds.Builder
            .BindBefore(EngineKeyFunctions.Use, new PointerInputCmdHandler(OnTargetSelected, outsidePrediction: true),
                typeof(ActionUIController), typeof(ConstructionSystem), typeof(DragDropSystem))
            .BindBefore(EngineKeyFunctions.UIRightClick, new PointerInputCmdHandler(OnTargetCancelled, outsidePrediction: true),
                typeof(ActionUIController))
            .Register<SWSubtleMessageEui>();
    }

    public override void Opened()
    {
        base.Opened();
        _window.OpenCentered();
    }

    public override void Closed()
    {
        base.Closed();
        StopTargetSelection();
        CommandBinds.Unregister<SWSubtleMessageEui>();
        _window.OnClose -= SendClosedMessage;
        _window.Close();
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);

        if (msg is SWSubtleMessageEuiMsg.Feedback feedback)
            _window.ShowFeedback(feedback.Text, feedback.Success);
    }

    private void ToggleTargetSelection()
    {
        if (_selectingTarget)
        {
            StopTargetSelection();
            _window.ShowFeedback(Loc.GetString("sw-subtle-message-ui-target-cancelled"), false);
            return;
        }

        _selectingTarget = true;
        _window.ShowFeedback(Loc.GetString("sw-subtle-message-ui-targeting"), true);
    }

    private void OnSendInRadius(SWSubtleMessageEuiMsg.SendInRadius message)
    {
        StopTargetSelection();
        SendMessage(message);
    }

    private void StopTargetSelection()
    {
        _selectingTarget = false;
    }

    private bool OnTargetSelected(in PointerInputCmdArgs args)
    {
        if (!_timing.IsFirstTimePredicted || !_selectingTarget)
            return false;

        if (args.EntityUid is not { Valid: true } target)
            return true;

        StopTargetSelection();

        if (_window.CreateSendToPlayerMessage(_entityManager.GetNetEntity(target)) is { } message)
            SendMessage(message);

        return true;
    }

    private bool OnTargetCancelled(in PointerInputCmdArgs args)
    {
        if (!_timing.IsFirstTimePredicted || !_selectingTarget)
            return false;

        StopTargetSelection();
        _window.ShowFeedback(Loc.GetString("sw-subtle-message-ui-target-cancelled"), false);
        return true;
    }

    private void SendClosedMessage()
    {
        SendMessage(new CloseEuiMessage());
    }
}

using Content.Client._SW.UserInterface;
using Content.Shared._SW.ForceAbilities.Mastery;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;

namespace Content.Client._SW.ForceUsers.Mastery;

public sealed class SWForceMasteryBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private SWForceMasteryWindow? _window;

    protected override void Open()
    {
        base.Open();
        var draft = EntMan.EnsureComponent<SWForceMasteryDraftComponent>(Owner);
        _window = this.CreateWindow<SWForceMasteryWindow>();
        _window.SetDraft(draft.Actions);
        _window.OnConfirm += selection => SendMessage(new SWForceMasteryConfirmMessage(selection));
        _window.OpenCentered();
        SWWindowFit.Fit(_window);
        SendMessage(new SWForceMasteryRequestMessage());
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        switch (message)
        {
            case SWForceMasteryState snapshot:
                _window?.SetState(snapshot);
                break;
            case SWForceMasteryRejectedMessage:
                _window?.ShowRejection();
                break;
        }
    }
}

[RegisterComponent]
public sealed partial class SWForceMasteryDraftComponent : Component
{
    public readonly HashSet<EntProtoId> Actions = new();
}

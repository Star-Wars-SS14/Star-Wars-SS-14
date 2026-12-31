using Content.Shared._SW.FieldGenerators;
using Robust.Client.UserInterface;

namespace Content.Client._SW.FieldGenerators;

public sealed class SWFieldGeneratorBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private SWFieldGeneratorWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<SWFieldGeneratorWindow>();
        _window.PowerRequested += enabled => SendMessage(new SWFieldGeneratorPowerMessage(enabled));
        _window.RadiusRequested += radius => SendMessage(new SWFieldGeneratorRadiusMessage(radius));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is SWFieldGeneratorUiState field)
            _window?.UpdateState(field);
    }
}

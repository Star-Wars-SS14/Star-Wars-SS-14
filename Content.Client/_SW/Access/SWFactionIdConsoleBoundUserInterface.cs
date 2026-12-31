using Content.Shared._SW.Access;
using Content.Shared.Containers.ItemSlots;
using Robust.Shared.Prototypes;

namespace Content.Client._SW.Access;

public sealed partial class SWFactionIdConsoleBoundUserInterface : BoundUserInterface
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    private SWFactionIdConsoleWindow? _window;

    public SWFactionIdConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey) { }

    protected override void Open()
    {
        base.Open();
        if (!EntMan.TryGetComponent<SWFactionIdConsoleComponent>(Owner, out var console))
            return;
        _window = new SWFactionIdConsoleWindow(console, _prototypes)
        {
            Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName,
        };
        _window.PrivilegedIdButton.OnPressed += _ => SendMessage(new ItemSlotButtonPressedEvent(SWFactionIdConsoleComponent.PrivilegedIdCardSlotId));
        _window.TargetIdButton.OnPressed += _ => SendMessage(new ItemSlotButtonPressedEvent(SWFactionIdConsoleComponent.TargetIdCardSlotId));
        _window.OnSubmit += SendMessage;
        _window.OnClose += Close;
        _window.OpenCentered();
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is SWFactionIdConsoleState faction)
            _window?.UpdateState(faction);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            _window?.Dispose();
    }
}

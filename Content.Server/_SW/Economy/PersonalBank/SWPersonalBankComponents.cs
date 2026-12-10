namespace Content.Server._SW.Economy.PersonalBank;

[RegisterComponent]
public sealed partial class SWPersonalBankTerminalComponent : Component { }

// This component is server-only and belongs to the mind, never the body or terminal.
[RegisterComponent]
public sealed partial class SWPersonalBankAccountComponent : Component
{
    public int Balance;
}

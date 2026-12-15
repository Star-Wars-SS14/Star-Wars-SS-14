using Content.Shared._SW.Economy.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.Economy.PersonalBank;

[RegisterComponent]
public sealed partial class SWPersonalBankTerminalComponent : Component { }

// This component is server-only and belongs to the mind, never the body or terminal.
[RegisterComponent]
public sealed partial class SWPersonalBankAccountComponent : Component
{
    [DataField]
    public ProtoId<SWCurrencyPrototype> Currency = "SWEmpireCreditCurrency";

    public int Balance;
}

// An operation nonce and sequence belong to the actor's current terminal session.
[RegisterComponent]
public sealed partial class SWPersonalBankSessionComponent : Component
{
    public EntityUid? Terminal;
    public Guid Id;
    public int LastSequence;
}

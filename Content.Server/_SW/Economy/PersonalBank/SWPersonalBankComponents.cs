using Content.Shared._SW.Economy.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.Economy.PersonalBank;

[RegisterComponent]
public sealed partial class SWPersonalBankTerminalComponent : Component { }

// The link is server-only. Possession of this particular item authorizes transactions.
[RegisterComponent]
public sealed partial class SWPersonalBankCardComponent : Component
{
    public EntityUid Mind;
}

// This component is server-only and belongs to the mind, never the body or terminal.
[RegisterComponent]
public sealed partial class SWPersonalBankAccountComponent : Component
{
    [DataField]
    public ProtoId<SWCurrencyPrototype> Currency = "SWEmpireCreditCurrency";

    public EntityUid Card;
    public int Balance;
    // Capacity reserved for returning or settling an in-progress transaction.
    public int ReservedCapacity;
    public ulong Version;
}

using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._SW.ForceAbilities.Mastery;

[Serializable, NetSerializable]
public enum SWForceMasterySide : byte
{
    Jedi,
    Sith,
}

[Serializable, NetSerializable]
public enum SWForceMasteryUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public readonly record struct SWForceMasteryOffer(EntProtoId Action, int Cost, LocId? Description, TimeSpan? Cooldown, bool Common);

[Serializable, NetSerializable]
public sealed class SWForceMasteryState(
    SWForceMasterySide side,
    int budget,
    SWForceMasteryOffer[] offers,
    EntProtoId[]? confirmed) : BoundUserInterfaceMessage
{
    public readonly SWForceMasterySide Side = side;
    public readonly int Budget = budget;
    public readonly SWForceMasteryOffer[] Offers = offers;
    public readonly EntProtoId[]? Confirmed = confirmed;
}

[Serializable, NetSerializable]
public sealed class SWForceMasteryRequestMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class SWForceMasteryConfirmMessage(EntProtoId[] actions) : BoundUserInterfaceMessage
{
    public readonly EntProtoId[] Actions = actions;
}

[Serializable, NetSerializable]
public sealed class SWForceMasteryRejectedMessage : BoundUserInterfaceMessage;

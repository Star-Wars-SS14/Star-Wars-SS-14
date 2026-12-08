using Content.Shared.DoAfter;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._SW.ZLevels;

public enum SWZDigAction : byte
{
    Open,
    Seal,
    ClearSoil,
}

[Serializable, NetSerializable]
public sealed partial class SWZDigDoAfterEvent(MapCoordinates cell, SWZDigAction action) : DoAfterEvent
{
    [DataField]
    public MapCoordinates Cell = cell;

    [DataField]
    public SWZDigAction Action = action;

    public override DoAfterEvent Clone() => new SWZDigDoAfterEvent(Cell, Action);
}

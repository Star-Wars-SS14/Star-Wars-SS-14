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
public sealed partial class SWZDigDoAfterEvent : DoAfterEvent
{
    [DataField]
    public MapCoordinates Cell;

    [DataField]
    public SWZDigAction Action;

    public SWZDigDoAfterEvent()
    {
    }

    public SWZDigDoAfterEvent(MapCoordinates cell, SWZDigAction action)
    {
        Cell = cell;
        Action = action;
    }

    public override DoAfterEvent Clone() => new SWZDigDoAfterEvent(Cell, Action);
}

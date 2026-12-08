using System.Collections.Generic;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._SW.ZLevels;

/// <summary>Defines a stack of static, XY-aligned maps. Level zero is required.</summary>
[Prototype("swZStack")]
public sealed partial class SWZStackPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public Dictionary<int, ResPath> Levels = new();

    [DataField]
    public bool Excavation;
}

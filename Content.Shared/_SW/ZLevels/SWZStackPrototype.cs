using System.Collections.Generic;
using System.Numerics;
using Content.Shared._SW.GlobalWar;
using Content.Shared.Maps;
using Robust.Shared.Prototypes;
using Robust.Shared.Maths;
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

    /// <summary>When set, attach levels to this already loaded gameplay surface rather than loading Z=0 again.</summary>
    [DataField(serverOnly: true, customTypeSerializer: typeof(SWGlobalWarMapIdValidator))]
    public ProtoId<GameMapPrototype>? SurfaceGameMap;

    [DataField]
    public Vector2 GridOrigin;

    [DataField]
    public List<Vector2> Entrances = new();

    /// <summary>World XY bounds of an optional opening, with edges on tile boundaries.</summary>
    [DataField]
    public Box2? Rift;

    /// <summary>Optional openings on nonzero levels, using the same cover and railing as Rift.</summary>
    [DataField]
    public Dictionary<int, Box2> AdditionalRifts = new();

    [DataField]
    public EntProtoId RiftCover = "CMWallRock";

    [DataField]
    public EntProtoId RiftRailing = "SWZRiftRailing";

    [DataField]
    public HashSet<string> ExcavatableSurfaceTiles = new() { "FloorAsteroidSand" };
}

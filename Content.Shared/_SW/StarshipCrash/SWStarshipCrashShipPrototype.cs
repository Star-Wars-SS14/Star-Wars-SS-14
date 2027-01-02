using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.Shared._SW.StarshipCrash;

[Prototype("swStarshipCrashShip")]
public sealed partial class SWStarshipCrashShipPrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField] public int Weight = 1;
    [DataField(required: true)] public LocId Warning = default!;
    [DataField(required: true)] public SoundSpecifier Radio = default!;
    [DataField(required: true)] public List<EntProtoId> Loot = new();
    [DataField] public List<EntProtoId> Scrap = new();
    [DataField] public EntProtoId? Recorder;
    [DataField(required: true)] public ResPath Texture = ResPath.Empty;
    [DataField(required: true)] public Vector2i FrameSize;
    [DataField] public float CropTop;
    [DataField(required: true)] public float NozzleX;
    [DataField] public float NozzleY;
}

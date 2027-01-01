using Content.Shared._SW.Holocomm;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Utility;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Maths;

namespace Content.Client._SW.Holocomm;

/// <summary>Positions only call projections in the wearer's screen-local hand space.</summary>
public sealed partial class SWHolocommProjectionSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IEyeManager _eye = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<SWHolocommProjectionComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var projection, out var sprite, out var xform))
        {
            var wearer = xform.ParentUid;
            if (!TryComp<SpriteComponent>(wearer, out var body))
                continue;
            var angle = _transform.GetWorldRotation(Transform(wearer)) + _eye.CurrentEye.Rotation;
            var direction = body.EnableDirectionOverride
                ? body.DirectionOverride.Convert(RsiDirectionType.Dir4).Convert()
                : SpriteComponent.Layer.GetDirection(RsiDirectionType.Dir4, angle).Convert();
            var offset = direction switch
            {
                Direction.North => projection.NorthOffset,
                Direction.East => projection.EastOffset,
                Direction.West => projection.WestOffset,
                _ => projection.SouthOffset,
            };
            // Keep the projection behind the wearer when viewed from behind.
            var drawDepth = body.DrawDepth + (direction == Direction.North ? -1 : 1);
            if (sprite.DrawDepth != drawDepth)
                _sprites.SetDrawDepth((uid, sprite), drawDepth);

            if (sprite.Offset != offset)
                _sprites.SetOffset((uid, sprite), offset);
        }
    }
}

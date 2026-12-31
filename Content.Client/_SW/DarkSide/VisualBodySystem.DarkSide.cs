using Content.Client._SW.DarkSide;
using Content.Shared._SW.DarkSide;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Shared.Maths;

namespace Content.Client.Body;

public sealed partial class VisualBodySystem
{
    private static Color BlendDarkSide(Color original, SWDarkSideStyle? style) => style == null ? original :
        Color.InterpolateBetween(original, style.SkinTint, Math.Clamp(style.SkinBlend, 0f, 1f));

    private void ApplyDarkSideMarking(Entity<SpriteComponent?> target, Marking marking, MarkingPrototype proto, int layer, int index)
    {
        if (!proto.SWDarkSideTint)
            return;
        var style = EntityManager.System<SWDarkSideVisualSystem>().GetStyle(target.Owner);
        if (style == null)
            return;
        var original = layer < marking.MarkingColors?.Count ? marking.MarkingColors[layer] : Color.White;
        _sprite.LayerSetColor(target, index, BlendDarkSide(original, style));
    }

    public void RefreshDarkSideMarkings(Entity<VisualOrganMarkingsComponent> organ, EntityUid target, bool clear)
    {
        var style = clear ? null : EntityManager.System<SWDarkSideVisualSystem>().GetStyle(target);
        foreach (var marking in AllMarkings(organ))
        {
            if (!_marking.TryGetMarking(marking, out var proto) || !proto.SWDarkSideTint)
                continue;
            for (var layer = 0; layer < proto.Sprites.Count; layer++)
            {
                var data = proto.Sprites[layer];
                if (!_sprite.LayerMapTryGet(target, data.GetLayerID(proto.ID), out var index, false))
                    continue;
                var original = layer < marking.MarkingColors?.Count ? marking.MarkingColors[layer] : Color.White;
                _sprite.LayerSetColor(target, index, BlendDarkSide(original, style));
            }
        }
    }
    public bool IsDarkSideHead(Entity<VisualOrganComponent> organ) => organ.Comp.Layer.Equals(HumanoidVisualLayers.Head);

    public void RefreshDarkSideOrgan(Entity<VisualOrganComponent> organ, EntityUid target, bool clear)
    {
        if (!_sprite.LayerMapTryGet(target, organ.Comp.Layer, out var index, false))
            return;
        if (!HasComp<SWDarkSideAppliedComponent>(target) && (clear || EntityManager.System<SWDarkSideVisualSystem>().GetStyle(target) == null))
            return;
        _sprite.LayerSetData(target, index, organ.Comp.Data);
        ApplyDarkSide(organ, target, clear);
    }

    private void ApplyDarkSide(Entity<VisualOrganComponent> organ, EntityUid target, bool clear = false)
    {
        if (organ.Comp.Layer is not HumanoidVisualLayers layer ||
            !_sprite.LayerMapTryGet(target, layer, out var index, false))
            return;

        var darkSide = EntityManager.System<SWDarkSideVisualSystem>();
        var style = clear ? null : darkSide.GetStyle(target);
        if (style == null && !HasComp<SWDarkSideAppliedComponent>(target))
            return;
        if (style != null)
            EnsureComp<SWDarkSideAppliedComponent>(target);
        if (layer == HumanoidVisualLayers.Eyes)
        {
            if (!_sprite.TryGetLayer(target, index, out var spriteLayer, false))
                return;
            var saved = CompOrNull<SWDarkSideEyesComponent>(target);
            var glowingEyes = style?.GlowingEyes == true;
            if (glowingEyes && saved == null)
            {
                saved = EnsureComp<SWDarkSideEyesComponent>(target);
                saved.Shader = spriteLayer.ShaderPrototype?.ToString();
            }
            if (style != null)
                _sprite.LayerSetColor(target, index, style.EyeColor);
            else
                _sprite.LayerSetColor(target, index, organ.Comp.Data.Color ?? Color.White);

            if (glowingEyes)
                _sprite.LayerSetData(target, index, new PrototypeLayerData { Shader = "unshaded" });
            else if (saved != null)
            {
                _sprite.LayerSetData(target, index, new PrototypeLayerData { Shader = organ.Comp.Data.Shader ?? saved.Shader ?? "" });
                RemComp<SWDarkSideEyesComponent>(target);
            }
            return;
        }

        if (layer == HumanoidVisualLayers.Head)
            darkSide.ApplyFace(target, index, style?.FaceState);

        if (layer is not (HumanoidVisualLayers.Head or HumanoidVisualLayers.Chest or
            HumanoidVisualLayers.RArm or HumanoidVisualLayers.LArm or HumanoidVisualLayers.RHand or
            HumanoidVisualLayers.LHand or HumanoidVisualLayers.RLeg or HumanoidVisualLayers.LLeg or
            HumanoidVisualLayers.RFoot or HumanoidVisualLayers.LFoot or HumanoidVisualLayers.Snout or
            HumanoidVisualLayers.HeadSide or HumanoidVisualLayers.HeadTop or HumanoidVisualLayers.Tail))
            return;

        var original = organ.Comp.Data.Color ?? Color.White;
        _sprite.LayerSetColor(target, index, BlendDarkSide(original, style));
    }
}

[RegisterComponent]
public sealed partial class SWDarkSideEyesComponent : Component
{
    public string? Shader;
}

[RegisterComponent]
public sealed partial class SWDarkSideAppliedComponent : Component
{
}

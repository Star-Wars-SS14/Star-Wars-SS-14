using Content.Client.DisplacementMap;
using Content.Client.Toggleable;
using Content.Shared._SW.ForceAbilities;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Toggleable;
using Robust.Client.GameObjects;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.TypeSerializers.Implementations;

namespace Content.Client._SW.ForceAbilities;

/// <summary>Replaces the held saber layers while its block is raised.</summary>
public sealed partial class SWWeaponBlockVisualsSystem : EntitySystem
{
    [Dependency] private DisplacementMapSystem _displacement = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private ISerializationManager _serialization = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWWeaponBlockComponent, GetInhandVisualsEvent>(OnGetInhandVisuals,
            after: [typeof(ToggleableVisualsSystem)]);
        SubscribeLocalEvent<SWWeaponBlockComponent, HeldVisualsUpdatedEvent>(OnHeldVisualsUpdated);
    }

    private void OnGetInhandVisuals(EntityUid uid, SWWeaponBlockComponent component, GetInhandVisualsEvent args)
    {
        if (component.BlockInhand == null ||
            !TryComp(uid, out AppearanceComponent? appearance) ||
            !_appearance.TryGetData<bool>(uid, SWWeaponBlockVisuals.Blocking, out var blocking, appearance) || !blocking ||
            !_appearance.TryGetData<bool>(uid, ToggleableVisuals.Enabled, out var enabled, appearance) || !enabled)
            return;

        var hand = args.Location switch
        {
            HandLocation.Left => "left",
            HandLocation.Right => "right",
            _ => null,
        };
        if (hand == null)
            return;

        var hiltKey = $"inhand-{hand}";
        var bladeKey = $"{hiltKey}-toggle";
        for (var i = 0; i < args.Layers.Count; i++)
        {
            var (key, original) = args.Layers[i];
            var isHilt = key == hiltKey || key == $"wielded-{hiltKey}";
            if (!isHilt && key != bladeKey)
                continue;

            PrototypeLayerData layer = new();
            _serialization.CopyTo(original, ref layer, notNullableOverride: true);
            layer.RsiPath = component.BlockInhand.Value.ToString();
            layer.TexturePath = null;
            layer.State = isHilt ? hiltKey : $"{hiltKey}-blade";
            args.Layers[i] = (key, layer);
        }
    }

    private void OnHeldVisualsUpdated(EntityUid uid, SWWeaponBlockComponent component, HeldVisualsUpdatedEvent args)
    {
        if (component.BlockInhand == null || args.RevealedLayers.Count == 0 ||
            !TryComp(args.User, out SpriteComponent? sprite) ||
            !TryComp(args.User, out HandsComponent? hands))
            return;

        foreach (var hand in new[] { "left", "right" })
        {
            var hilt = $"inhand-{hand}";
            var blade = $"{hilt}-blade";
            var hiltKey = args.RevealedLayers.Contains(hilt) ? hilt : $"wielded-{hilt}";
            var bladeKey = $"{hilt}-toggle";
            if (!args.RevealedLayers.Contains(hiltKey) || !args.RevealedLayers.Contains(bladeKey) ||
                !_sprite.LayerMapTryGet((args.User, sprite), hiltKey, out var hiltIndex, false) ||
                !_sprite.LayerMapTryGet((args.User, sprite), bladeKey, out var bladeIndex, false) ||
                sprite[hiltIndex] is not SpriteComponent.Layer hiltLayer ||
                sprite[bladeIndex] is not SpriteComponent.Layer bladeLayer ||
                hiltLayer.State.Name != hilt || bladeLayer.State.Name != blade ||
                hiltLayer.RSI?.Path != SpriteSpecifierSerializer.TextureRoot / component.BlockInhand.Value ||
                bladeLayer.RSI?.Path != SpriteSpecifierSerializer.TextureRoot / component.BlockInhand.Value)
                continue;

            var displacement = hand == "left" ? hands.LeftHandDisplacement : hands.RightHandDisplacement;

            // Insert in reverse order at zero, leaving hilt behind blade and both behind the body.
            AddBehind(bladeLayer, blade, $"sw-block-{hand}-blade-behind", displacement);
            AddBehind(hiltLayer, hilt, $"sw-block-{hand}-hilt-behind", displacement);
        }

        void AddBehind(SpriteComponent.Layer front, string state, string key, Content.Shared.DisplacementMap.DisplacementData? displacement)
        {
            if (args.RevealedLayers.Contains(key) || _sprite.LayerMapTryGet((args.User, sprite), key, out _, false))
                return;

            var shader = front.ShaderPrototype?.ToString();
            if (displacement?.ShaderOverride != null)
            {
                if (shader == displacement.ShaderOverrideUnshaded)
                    shader = "unshaded";
                else if (shader == displacement.ShaderOverride)
                    shader = null;
            }

            var index = _sprite.AddRsiLayer((args.User, sprite), $"{state}-behind", front.RSI, index: 0);
            _sprite.LayerSetData((args.User, sprite), index, new PrototypeLayerData
            {
                Color = front.Color,
                Shader = shader,
                Scale = front.Scale,
                Rotation = front.Rotation,
                Offset = front.Offset,
            });
            _sprite.LayerMapSet((args.User, sprite), key, index);
            args.RevealedLayers.Add(key);
            if (displacement != null &&
                _displacement.TryAddDisplacement(displacement, (args.User, sprite), index, key, out var displacementKey))
                args.RevealedLayers.Add(displacementKey);
        }
    }

}

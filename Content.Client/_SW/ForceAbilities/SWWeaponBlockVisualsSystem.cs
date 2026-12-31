using Content.Client.DisplacementMap;
using Content.Client.Toggleable;
using Content.Shared._SW.ForceAbilities;
using Content.Client._SW.SaberEffects;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Toggleable;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.TypeSerializers.Implementations;

namespace Content.Client._SW.ForceAbilities;

/// <summary>Replaces the held saber layers while its block is raised.</summary>
public sealed partial class SWWeaponBlockVisualsSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private DisplacementMapSystem _displacement = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IResourceCache _resources = default!;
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
        if (EntityManager.System<SWSaberMotionSystem>().TryApplyHeldSaberVisuals(uid, args))
            return;

        if (component.BlockInhand == null ||
            !TryComp(uid, out AppearanceComponent? appearance) ||
            !_appearance.TryGetData<bool>(uid, SWWeaponBlockVisuals.Blocking, out var blocking, appearance) || !blocking ||
            !_appearance.TryGetData<bool>(uid, ToggleableVisuals.Enabled, out var enabled, appearance) || !enabled ||
            !_resources.TryGetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / component.BlockInhand.Value, out var resource))
            return;

        var hand = args.Location.ToString().ToLowerInvariant();
        var hilt = $"inhand-{hand}";
        var blade = $"{hilt}-blade";
        if (!resource.RSI.TryGetState(hilt, out _) ||
            !resource.RSI.TryGetState(blade, out _) ||
            !resource.RSI.TryGetState($"{hilt}-behind", out _) ||
            !resource.RSI.TryGetState($"{blade}-behind", out _))
            return;

        var hiltIndex = args.Layers.FindIndex(layer => layer.Item1 == hilt || layer.Item1 == $"wielded-{hilt}");
        var bladeIndex = args.Layers.FindIndex(layer => layer.Item1 == $"{hilt}-toggle");
        if (hiltIndex < 0 || bladeIndex < 0)
            return;

        var (hiltKey, originalHilt) = args.Layers[hiltIndex];
        var (bladeKey, originalBlade) = args.Layers[bladeIndex];
        var hiltLayer = MakeLayer(originalHilt, hilt);
        var bladeLayer = MakeLayer(originalBlade, blade);
        args.Layers[hiltIndex] = (hiltKey, hiltLayer);
        args.Layers[bladeIndex] = (bladeKey, bladeLayer);

        PrototypeLayerData MakeLayer(PrototypeLayerData original, string state)
        {
            var layer = _serialization.CreateCopy(original, notNullableOverride: true);
            layer.RsiPath = component.BlockInhand.Value.ToString();
            layer.TexturePath = null;
            layer.State = state;
            return layer;
        }
    }

    private void OnHeldVisualsUpdated(EntityUid uid, SWWeaponBlockComponent component, HeldVisualsUpdatedEvent args)
    {
        if (component.BlockInhand == null || args.RevealedLayers.Count == 0 ||
            !TryComp(args.User, out SpriteComponent? sprite) ||
            !TryComp(args.User, out HandsComponent? hands) ||
            !_hands.IsHolding((args.User, hands), uid, out var handId) ||
            !_hands.TryGetHand((args.User, hands), handId, out var heldHand))
            return;

        var hand = heldHand.Value.Location.ToString().ToLowerInvariant();
        var hilt = $"inhand-{hand}";
        var blade = $"{hilt}-blade";
        var hiltKey = args.RevealedLayers.Contains(hilt) ? hilt : $"wielded-{hilt}";
        if (!TryBlockLayer(hiltKey, hilt, out var hiltLayer) ||
            !TryBlockLayer($"{hilt}-toggle", blade, out var bladeLayer))
            return;

        var displacement = heldHand.Value.Location switch
        {
            HandLocation.Left => hands.LeftHandDisplacement,
            HandLocation.Right => hands.RightHandDisplacement,
            _ => hands.HandDisplacement,
        };

        // Insert in reverse order at zero, leaving hilt behind blade and both behind the body.
        AddBehind(bladeLayer, blade, $"sw-block-{hand}-blade-behind");
        AddBehind(hiltLayer, hilt, $"sw-block-{hand}-hilt-behind");

        bool TryBlockLayer(string key, string state, out SpriteComponent.Layer layer)
        {
            layer = default!;
            if (!args.RevealedLayers.Contains(key) ||
                !_sprite.TryGetLayer((args.User, sprite), key, out var found, false) ||
                found.State.Name != state ||
                found.RSI?.Path != SpriteSpecifierSerializer.TextureRoot / component.BlockInhand.Value)
                return false;
            layer = found;
            return true;
        }

        void AddBehind(SpriteComponent.Layer front, string state, string key)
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

using Content.Client.Toggleable;
using Content.Shared._SW.ForceAbilities;
using Content.Shared.Hands;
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
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private ISerializationManager _serialization = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWWeaponBlockComponent, GetInhandVisualsEvent>(OnGetInhandVisuals,
            after: [typeof(ToggleableVisualsSystem)]);
    }

    private void OnGetInhandVisuals(EntityUid uid, SWWeaponBlockComponent component, GetInhandVisualsEvent args)
    {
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

        var behindHiltKey = $"sw-block-{hand}-hilt-behind";
        var behindBladeKey = $"sw-block-{hand}-blade-behind";
        var behindHilt = MakeLayer(originalHilt, $"{hilt}-behind");
        var behindBlade = MakeLayer(originalBlade, $"{blade}-behind");
        behindHilt.MapKeys = null;
        behindBlade.MapKeys = null;
        // Both are inserted at zero, leaving the hilt behind the blade.
        args.Layers.Add((behindBladeKey, behindBlade));
        args.Layers.Add((behindHiltKey, behindHilt));
        args.BehindLayers ??= new();
        args.BehindLayers.Add(behindHiltKey);
        args.BehindLayers.Add(behindBladeKey);

        PrototypeLayerData MakeLayer(PrototypeLayerData original, string state)
        {
            var layer = _serialization.CreateCopy(original, notNullableOverride: true);
            layer.RsiPath = component.BlockInhand.Value.ToString();
            layer.TexturePath = null;
            layer.State = state;
            return layer;
        }
    }
}

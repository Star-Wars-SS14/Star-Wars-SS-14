using Content.Client.Toggleable;
using Content.Shared._SW.ForceAbilities;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Toggleable;
using Robust.Client.GameObjects;
using Robust.Shared.Serialization.Manager;

namespace Content.Client._SW.ForceAbilities;

/// <summary>Replaces the held saber layers while its block is raised.</summary>
public sealed partial class SWWeaponBlockVisualsSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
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
}

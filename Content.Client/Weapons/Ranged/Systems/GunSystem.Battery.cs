using Content.Shared._SW.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Prototypes;

namespace Content.Client.Weapons.Ranged.Systems;

public sealed partial class GunSystem
{
    protected override void InitializeBattery()
    {
        base.InitializeBattery();

        SubscribeLocalEvent<BatteryAmmoProviderComponent, UpdateAmmoCounterEvent>(OnAmmoCountUpdate);
        SubscribeLocalEvent<BatteryAmmoProviderComponent, AmmoCounterControlEvent>(OnControl);
    }

    private void OnAmmoCountUpdate(Entity<BatteryAmmoProviderComponent> ent, ref UpdateAmmoCounterEvent args)
    {
        if (args.Control is not BoxesStatusControl boxes)
            return;

        boxes.Update(ent.Comp.Shots, ent.Comp.Capacity);
    }

    // SW start: read the muzzle flash color from the projectile's ammo prototype.
    private void OnControl(Entity<BatteryAmmoProviderComponent> ent, ref AmmoCounterControlEvent args)
    {
        Color? color = null;

        if (ProtoMan.TryIndex<EntityPrototype>(ent.Comp.Prototype, out var projectileProto) &&
            projectileProto.TryComp<AmmoComponent>(out var ammo, Factory) &&
            ammo.MuzzleFlash is { } muzzleFlash &&
            ProtoMan.TryIndex<EntityPrototype>(muzzleFlash, out var effectProto) &&
            effectProto.TryComp<SWMuzzleFlashComponent>(out var swFlash, Factory))
        {
            color = swFlash.Color;
        }

        args.Control = new BoxesStatusControl(color);
    }
    // SW end
}

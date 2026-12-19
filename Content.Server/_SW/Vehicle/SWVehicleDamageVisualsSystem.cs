using Content.Shared._SW.Vehicle;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Robust.Shared.GameObjects;

namespace Content.Server._SW.Vehicle;

/// <summary>
/// SW: flips the vehicle sprite to the damaged state once total damage crosses the threshold.
/// </summary>
public sealed partial class SWVehicleDamageVisualsSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private DamageableSystem _damageable = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWVehicleDamageVisualsComponent, DamageChangedEvent>(OnDamageChanged);
    }

    private void OnDamageChanged(Entity<SWVehicleDamageVisualsComponent> ent, ref DamageChangedEvent args)
    {
        if (ent.Comp.Damaged || !TryComp<DamageableComponent>(ent, out var damageable))
            return;

        if (_damageable.GetTotalDamage((ent.Owner, damageable)) < ent.Comp.DamagedThreshold)
            return;

        ent.Comp.Damaged = true;
        _appearance.SetData(ent.Owner, SWVehicleDamageVisuals.Damaged, true);
        Dirty(ent);
    }
}

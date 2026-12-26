using Content.Shared.Inventory.Events;

namespace Content.Shared._SW.Items;

[RegisterComponent]
public sealed partial class SWExchangeRigComponent : Component
{
    // Only enabled synchronously during a validated cutting interaction on the server.
    public bool Cutting;
}

[RegisterComponent]
public sealed partial class SWExchangeRigKitComponent : Component;

[RegisterComponent]
public sealed partial class SWExchangeRigDetonatorComponent : Component
{
    [DataField]
    public EntityUid? Rig;
}

public sealed partial class SWExchangeRigLockSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWExchangeRigComponent, BeingUnequippedAttemptEvent>(OnUnequip);
    }

    private void OnUnequip(Entity<SWExchangeRigComponent> ent, ref BeingUnequippedAttemptEvent args)
    {
        if (args.User != args.UnEquipTarget && ent.Comp.Cutting)
            return;

        args.Reason = "sw-exchange-rig-cannot-remove";
        args.Cancel();
    }
}

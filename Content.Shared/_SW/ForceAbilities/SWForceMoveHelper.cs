using Content.Shared._SW.Vehicle;
using Content.Shared.Mech.Components;
using Robust.Shared.GameObjects;

namespace Content.Shared._SW.ForceAbilities;

public static class SWForceMoveHelper
{
    public static bool IsVehicleOrMech(IEntityManager entityManager, EntityUid uid)
    {
        return entityManager.HasComponent<SWVehicleComponent>(uid) ||
               entityManager.HasComponent<MechComponent>(uid);
    }
}

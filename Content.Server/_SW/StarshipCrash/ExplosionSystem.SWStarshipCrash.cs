using Robust.Shared.Map;
using System.Numerics;

namespace Content.Server.Explosion.EntitySystems;

public sealed partial class ExplosionSystem
{
    // A queued blast can absorb another crash before it becomes active, retaining its original cause.
    internal bool IsSWCrashExplosionPending(EntityUid cause, string type, MapCoordinates impact)
    {
        bool Matches(EntityUid? source, string explosionType, MapCoordinates position, float combineDistance)
        {
            if (source == cause)
                return true;
            return explosionType == type && position.MapId == impact.MapId &&
                   Vector2.DistanceSquared(position.Position, impact.Position) <= combineDistance * combineDistance;
        }

        if (_activeExplosion is { } active && Matches(active.Cause, active.ExplosionType.ID, active.Epicenter,
                active.ExplosionType.MaxCombineDistance))
            return true;
        foreach (var queued in _queuedExplosions)
        {
            if (Matches(queued.Cause, queued.Proto.ID, queued.Epicenter, queued.Proto.MaxCombineDistance))
                return true;
        }
        return false;
    }
}

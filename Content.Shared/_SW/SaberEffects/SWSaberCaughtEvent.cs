using Robust.Shared.Serialization;

namespace Content.Shared._SW.SaberEffects;

[Serializable, NetSerializable]
public sealed class SWSaberCaughtEvent : EntityEventArgs
{
    public readonly NetEntity Weapon;
    public readonly NetEntity User;
    public readonly uint FlightId;

    public SWSaberCaughtEvent(NetEntity weapon, NetEntity user, uint flightId)
    {
        Weapon = weapon;
        User = user;
        FlightId = flightId;
    }
}

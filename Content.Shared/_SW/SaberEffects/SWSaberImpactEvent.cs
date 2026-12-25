using Robust.Shared.Map;
using Robust.Shared.Serialization;
namespace Content.Shared._SW.SaberEffects;

[Serializable, NetSerializable]
public enum SWSaberImpactKind : byte
{
    Physical,
    Saber,
    Blaster,
    Strike,
}

[Serializable, NetSerializable]
public sealed class SWSaberImpactEvent : EntityEventArgs
{
    public readonly NetCoordinates Position;
    public readonly Angle Incoming;
    public readonly Angle Outgoing;
    public readonly SWSaberImpactKind Kind;
    public readonly Color Color;
    public readonly Color? OtherColor;
    public readonly NetEntity? Weapon;
    public readonly NetEntity? OtherWeapon;

    public SWSaberImpactEvent(NetCoordinates position, Angle incoming, Angle outgoing, SWSaberImpactKind kind, Color color, Color? otherColor, NetEntity? weapon, NetEntity? otherWeapon)
    {
        Position = position;
        Incoming = incoming;
        Outgoing = outgoing;
        Kind = kind;
        Color = color;
        OtherColor = otherColor;
        Weapon = weapon;
        OtherWeapon = otherWeapon;
    }
}

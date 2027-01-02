using System.Numerics;
using Robust.Shared.Serialization;

namespace Content.Shared._SW.ForceAbilities;

[Serializable, NetSerializable]
public enum SWForceEffect : byte
{
    StunDroid,
    ProjectStone,
    ProjectMetal,
    Impact,
    Rescue,
    Armor,
    ArmorHit,
    Stasis,
    Meditation,
    Inspire,
    Wound,
    Fear,
    Charge,
    Scream,
    Drain,
    Lightning,
}

/// <summary>Visual cue only. Timings and gameplay effects are authoritative on the server.</summary>
[Serializable, NetSerializable]
public sealed class SWForceEffectEvent(
    SWForceEffect effect, NetEntity source, NetEntity target, float duration, Vector2 direction = default)
    : EntityEventArgs
{
    public readonly SWForceEffect Effect = effect;
    public readonly NetEntity Source = source;
    public readonly NetEntity Target = target;
    public readonly float Duration = duration;
    public readonly Vector2 Direction = direction;
}

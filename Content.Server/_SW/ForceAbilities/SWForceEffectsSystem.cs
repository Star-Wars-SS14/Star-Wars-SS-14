using System.Numerics;
using Content.Shared._SW.ForceAbilities;
using Robust.Shared.Player;

namespace Content.Server._SW.ForceAbilities;

public sealed partial class SWForceEffectsSystem : EntitySystem
{
    public void Play(SWForceEffect effect, EntityUid source, EntityUid target, float duration = 0.6f)
    {
        RaiseNetworkEvent(new SWForceEffectEvent(effect, GetNetEntity(source), GetNetEntity(target), duration),
            Filter.Pvs(target));
    }

    public void Stop(SWForceEffect effect, EntityUid target, EntityUid? source = null) =>
        Play(effect, source ?? target, target, 0f);

    public void Scream(EntityUid user, Vector2 worldDirection)
    {
        var caster = GetNetEntity(user);
        RaiseNetworkEvent(new SWForceEffectEvent(SWForceEffect.Scream, caster, caster, 0.55f, worldDirection),
            Filter.Pvs(user));
    }
}

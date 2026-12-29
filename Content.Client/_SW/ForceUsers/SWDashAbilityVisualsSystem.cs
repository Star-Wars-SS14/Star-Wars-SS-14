using Content.Shared._SW.ForceAbilities;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Standing;
using Robust.Client.GameObjects;
using Robust.Shared.Physics.Components;

namespace Content.Client._SW.ForceAbilities;

public sealed partial class SWDashAbilityVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private AnimationPlayerSystem _animationPlayer = default!;

    // A speed threshold below which we consider the character to be standing still
    private const float StandingThreshold = 0.1f;

    // Animation key used by RotationVisualizerSystem for knockdown/stand-up rotations
    private const string RotationAnimationKey = "rotate";

    // Accumulated sway time per entity, kept while the dash is active so pauses do not reset the phase
    private readonly Dictionary<EntityUid, float> _swayTimes = new();

    // Entities whose sprite rotation is currently controlled by dash sway
    private readonly HashSet<EntityUid> _appliedSway = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWDashAbilityComponent, ComponentShutdown>(OnDashShutdown);
    }

    private void OnDashShutdown(Entity<SWDashAbilityComponent> ent, ref ComponentShutdown args)
    {
        ResetSway(ent, resetTime: true);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var query = EntityQueryEnumerator<SWDashAbilityComponent, MobStateComponent>();
        while (query.MoveNext(out var ent, out var comp, out var mobState))
        {
            if (!comp.IsDashing ||
                _mobState.IsDead(ent, mobState) ||
                _mobState.IsCritical(ent, mobState))
            {
                ResetSway(ent, resetTime: true);
                continue;
            }

            if (_standing.IsDown(ent) ||
                _animationPlayer.HasRunningAnimation(ent, RotationAnimationKey) ||
                !TryComp<SpriteComponent>(ent, out _))
            {
                _appliedSway.Remove(ent);
                continue;
            }

            if (!TryComp<PhysicsComponent>(ent, out var physics) ||
                physics.LinearVelocity.LengthSquared() <= StandingThreshold * StandingThreshold)
            {
                ResetSway(ent, resetTime: false);
                continue;
            }

            var swayTime = _swayTimes.GetValueOrDefault(ent) + frameTime;
            _swayTimes[ent] = swayTime;

            var swayAngle = MathF.Sin(swayTime * comp.SwayFrequency) * comp.SwayAmplitude;
            _sprite.SetRotation(ent, new Angle(swayAngle));
            _appliedSway.Add(ent);
        }
    }

    private void ResetSway(EntityUid ent, bool resetTime)
    {
        if (resetTime)
            _swayTimes.Remove(ent);

        if (!_appliedSway.Remove(ent))
            return;

        if (Deleted(ent) ||
            !TryComp<SpriteComponent>(ent, out _) ||
            _standing.IsDown(ent) ||
            _animationPlayer.HasRunningAnimation(ent, RotationAnimationKey) ||
            TryComp<MobStateComponent>(ent, out var mobState) &&
            (_mobState.IsDead(ent, mobState) || _mobState.IsCritical(ent, mobState)))
        {
            return;
        }

        _sprite.SetRotation(ent, Angle.Zero);
    }
}

using System.Numerics;
using Robust.Shared.Map;

namespace Content.Shared.Gravity;

/// <summary>
/// Handles offsetting a sprite when there is no gravity
/// </summary>
public abstract partial class SharedFloatingVisualizerSystem : EntitySystem
{
    [Dependency] private SharedGravitySystem _gravity = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<FloatingVisualsComponent, ComponentStartup>(OnComponentStartup);
        SubscribeLocalEvent<FloatingVisualsComponent, WeightlessnessChangedEvent>(OnWeightlessnessChanged);
        SubscribeLocalEvent<ForcedFloatingComponent, ComponentStartup>(OnForcedFloatingStartup);
        SubscribeLocalEvent<ForcedFloatingComponent, ComponentShutdown>(OnForcedFloatingShutdown);
    }

    /// <summary>
    /// Offsets a sprite with a linear interpolation animation
    /// </summary>
    public virtual void FloatAnimation(EntityUid uid, Vector2 offset, string animationKey, float animationTime, bool stop = false) { }

    protected bool CanFloat(Entity<FloatingVisualsComponent> entity)
    {
        entity.Comp.CanFloat = HasComp<ForcedFloatingComponent>(entity.Owner) || _gravity.IsWeightless(entity.Owner);
        Dirty(entity);
        return entity.Comp.CanFloat;
    }

    private void OnForcedFloatingStartup(Entity<ForcedFloatingComponent> entity, ref ComponentStartup args)
    {
        if (!TryComp<FloatingVisualsComponent>(entity.Owner, out var visuals) ||
            !CanFloat((entity.Owner, visuals)))
        {
            return;
        }

        FloatAnimation(entity.Owner, visuals.Offset, visuals.AnimationKey, visuals.AnimationTime);
    }

    private void OnForcedFloatingShutdown(Entity<ForcedFloatingComponent> entity, ref ComponentShutdown args)
    {
        if (!TryComp<FloatingVisualsComponent>(entity.Owner, out var visuals))
            return;

        CanFloat((entity.Owner, visuals));
    }

    private void OnComponentStartup(Entity<FloatingVisualsComponent> entity, ref ComponentStartup args)
    {
        if (CanFloat(entity))
            FloatAnimation(entity, entity.Comp.Offset, entity.Comp.AnimationKey, entity.Comp.AnimationTime);
    }

    private void OnWeightlessnessChanged(Entity<FloatingVisualsComponent> entity, ref WeightlessnessChangedEvent args)
    {
        if (entity.Comp.CanFloat == args.Weightless)
            return;

        entity.Comp.CanFloat = CanFloat(entity);
        Dirty(entity);

        if (args.Weightless)
            FloatAnimation(entity, entity.Comp.Offset, entity.Comp.AnimationKey, entity.Comp.AnimationTime);
    }
}

using System.Numerics;
using Content.Client.Gravity;
using Content.Shared.Gravity;
using Content.Shared._SW.ForceAbilities.SWStrangulateAbility;
using Robust.Client.GameObjects;

namespace Content.Client._SW.ForceUsers;

/// <summary>
/// Plays the standard floating animation on a victim of SW strangulation,
/// even when the victim is affected by gravity.
/// </summary>
public sealed partial class SWStrangulateFloatingSystem : EntitySystem
{
    [Dependency] private FloatingVisualizerSystem _floating = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SWStrangulateOverlayController _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWBeingStrangulatedComponent, ComponentStartup>(OnStrangulationStart);
        SubscribeLocalEvent<SWBeingStrangulatedComponent, ComponentShutdown>(OnStrangulationEnd);
        SubscribeLocalEvent<SWBeingStrangulatedComponent, AnimationCompletedEvent>(OnAnimationCompleted,
            after: [typeof(FloatingVisualizerSystem)]);
    }

    private void OnStrangulationStart(Entity<SWBeingStrangulatedComponent> ent, ref ComponentStartup args)
    {
        PlayFloat(ent.Owner);
        _overlay.SetStrangulation(ent.Owner, true);
    }

    private void OnStrangulationEnd(Entity<SWBeingStrangulatedComponent> ent, ref ComponentShutdown args)
    {
        _overlay.SetStrangulation(ent.Owner, false);

        // In weightlessness the vanilla visualizer keeps the animation going on its own.
        if (TerminatingOrDeleted(ent.Owner) ||
            _gravity.IsWeightless(ent.Owner) ||
            !TryComp<FloatingVisualsComponent>(ent.Owner, out var visuals))
        {
            return;
        }

        _floating.FloatAnimation(ent.Owner, visuals.Offset, visuals.AnimationKey, visuals.AnimationTime, stop: true);
        if (TryComp<SpriteComponent>(ent.Owner, out var sprite))
            _sprite.SetOffset((ent.Owner, sprite), Vector2.Zero);
    }

    private void OnAnimationCompleted(Entity<SWBeingStrangulatedComponent> ent, ref AnimationCompletedEvent args)
    {
        // Manual stops (release, deletion) and shutdown must not start another cycle.
        if (!args.Finished ||
            TerminatingOrDeleted(ent.Owner) ||
            !TryComp<FloatingVisualsComponent>(ent.Owner, out var visuals) ||
            args.Key != visuals.AnimationKey)
        {
            return;
        }

        // The vanilla handler runs before us and stops the animation under gravity,
        // so the victim would otherwise stop floating while still held.
        PlayFloat(ent.Owner, visuals);
    }

    private void PlayFloat(EntityUid uid, FloatingVisualsComponent? visuals = null)
    {
        if (!Resolve(uid, ref visuals, false))
            return;

        _floating.FloatAnimation(uid, visuals.Offset, visuals.AnimationKey, visuals.AnimationTime);
    }
}

using System.Numerics;
using Content.Shared._SW.ForceAbilities;
using Robust.Client.Graphics;
using Robust.Shared.Timing;

namespace Content.Client._SW.ForceAbilities;

public sealed partial class SWForceEffectsSystem : EntitySystem
{
    [Dependency] private readonly IOverlayManager _overlays = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    private SWForceEffectOverlay _overlay = default!;
    private readonly List<Cue> _cues = new();

    internal readonly record struct Cue(SWForceEffect Effect, EntityUid Source, EntityUid Target,
        Vector2 StartPosition, float Direction, TimeSpan Started, float Duration);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<SWForceEffectEvent>(OnEffect);
        _overlays.AddOverlay(_overlay = new SWForceEffectOverlay(EntityManager, _timing, _cues));
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay(_overlay);
        _cues.Clear();
        base.Shutdown();
    }

    private void OnEffect(SWForceEffectEvent ev)
    {
        if (!TryGetEntity(ev.Target, out var target) || !TryComp(target, out TransformComponent? xform))
            return;

        var source = GetEntity(ev.Source);
        _cues.RemoveAll(c => c.Effect == ev.Effect && c.Target == target &&
            (ev.Effect != SWForceEffect.Drain || c.Source == source));
        if (ev.Duration <= 0)
            return;

        var position = _transform.GetWorldPosition(xform);
        var direction = ev.Direction;
        if (ev.Effect == SWForceEffect.Scream && source != target && TryComp(source, out TransformComponent? caster))
        {
            var origin = _transform.GetWorldPosition(caster);
            direction = position - origin;
            position = origin;
        }

        _cues.Add(new Cue(ev.Effect, source, target.Value, position, MathF.Atan2(direction.Y, direction.X),
            _timing.CurTime, ev.Duration));
    }

    public override void FrameUpdate(float frameTime)
    {
        if (_cues.Count == 0)
            return;

        var now = _timing.CurTime;
        for (var i = _cues.Count - 1; i >= 0; i--)
        {
            var cue = _cues[i];
            if ((now - cue.Started).TotalSeconds >= cue.Duration || !Exists(cue.Target))
                _cues.RemoveAt(i);
        }
    }
}

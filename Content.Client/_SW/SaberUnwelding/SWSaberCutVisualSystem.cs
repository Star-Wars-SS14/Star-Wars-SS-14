using System.Numerics;
using Content.Shared._SW.SaberUnwelding;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Timing;

namespace Content.Client._SW.SaberUnwelding;

/// <summary>Tracks only replicated cuts, keeping their cooling seam briefly after interruption.</summary>
public sealed partial class SWSaberCutVisualSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    private readonly Dictionary<EntityUid, CutVisual> _cuts = new();
    private readonly List<EntityUid> _expired = new();
    private SWSaberCutOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWSaberCutComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<SWSaberCutComponent, ComponentShutdown>(OnShutdown);
        _overlay = new SWSaberCutOverlay(EntityManager, _timing, _cuts);
        _overlays.AddOverlay(_overlay);
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay(_overlay);
        _cuts.Clear();
        base.Shutdown();
    }

    private void OnStartup(Entity<SWSaberCutComponent> ent, ref ComponentStartup args)
    {
        _cuts[ent.Owner] = new CutVisual(ent.Comp);
    }

    private void OnShutdown(Entity<SWSaberCutComponent> ent, ref ComponentShutdown args)
    {
        if (!_cuts.TryGetValue(ent.Owner, out var cut))
            return;

        var meta = MetaData(ent.Owner);
        var pause = meta.EntityPaused
            ? _meta.GetPauseTime(ent, meta)
            : TimeSpan.Zero;
        cut.Progress = GetProgress(ent.Comp, _timing.CurTime - pause);
        cut.Color = ent.Comp.BladeColor;
        cut.Stopped = _timing.CurTime;
        cut.Active = false;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _expired.Clear();
        foreach (var (uid, cut) in _cuts)
        {
            if (Deleted(uid) || (!cut.Active && _timing.CurTime - cut.Stopped >= SWSaberCutOverlay.FadeDuration))
                _expired.Add(uid);
        }
        foreach (var uid in _expired)
            _cuts.Remove(uid);
    }

    internal static float GetProgress(SWSaberCutComponent component, TimeSpan now)
    {
        if (component.Duration <= TimeSpan.Zero)
            return 0f;
        return Math.Clamp((float) ((now - component.Started) / component.Duration), 0f, 1f);
    }

    internal sealed class CutVisual(SWSaberCutComponent component)
    {
        public readonly SWSaberCutComponent Component = component;
        public bool Active = true;
        public float Progress;
        public Color Color;
        public TimeSpan Stopped;
    }
}

public sealed class SWSaberCutOverlay : Overlay
{
    internal static readonly TimeSpan FadeDuration = TimeSpan.FromSeconds(0.8);
    private static readonly Color Pale = Color.FromHex("#fff0c1");
    private readonly IEntityManager _entities;
    private readonly IGameTiming _timing;
    private readonly Dictionary<EntityUid, SWSaberCutVisualSystem.CutVisual> _cuts;
    private readonly SharedTransformSystem _transform;
    private readonly SharedContainerSystem _containers;
    private readonly MetaDataSystem _meta;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    internal SWSaberCutOverlay(IEntityManager entities, IGameTiming timing, Dictionary<EntityUid, SWSaberCutVisualSystem.CutVisual> cuts)
    {
        _entities = entities;
        _timing = timing;
        _cuts = cuts;
        _transform = entities.System<SharedTransformSystem>();
        _containers = entities.System<SharedContainerSystem>();
        _meta = entities.System<MetaDataSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var now = _timing.CurTime;
        var h = args.WorldHandle;
        var metaQuery = _entities.GetEntityQuery<MetaDataComponent>();
        foreach (var (uid, cut) in _cuts)
        {
            if (!_entities.TryGetComponent(uid, out TransformComponent? xform) ||
                !_entities.TryGetComponent(uid, out SpriteComponent? sprite) || !sprite.Visible ||
                xform.MapID != args.MapId || _containers.IsEntityOrParentInContainer(uid))
                continue;

            var origin = _transform.GetWorldPosition(xform);
            if (!args.WorldAABB.Enlarged(1f).Contains(origin))
                continue;

            var progress = cut.Progress;
            if (cut.Active)
            {
                var meta = metaQuery.GetComponent(uid);
                var pause = meta.EntityPaused ? _meta.GetPauseTime(uid, meta) : TimeSpan.Zero;
                progress = SWSaberCutVisualSystem.GetProgress(cut.Component, now - pause);
            }
            var fade = cut.Active ? 1f : Math.Clamp(1f - (float) ((now - cut.Stopped) / FadeDuration), 0f, 1f);
            var color = cut.Active ? cut.Component.BladeColor : cut.Color;
            var rotation = _transform.GetWorldRotation(xform);
            var seconds = (float) now.TotalSeconds;

            // A compact, slightly irregular seam traverses the surface over the whole action.
            Vector2 Point(float t) => origin + rotation.RotateVec(new Vector2(-0.31f + 0.62f * t, 0.1f * MathF.Sin(t * MathF.PI * 1.5f)));
            const int segments = 24;
            for (var i = 0; i < segments; i++)
            {
                var t0 = i / (float) segments;
                if (t0 >= progress)
                    break;
                var t1 = MathF.Min((i + 1f) / segments, progress);
                var heat = 0.3f + 0.7f * MathF.Exp(-MathF.Max(0f, progress - t1) * 4f);
                var a = Point(t0);
                var b = Point(t1);
                h.DrawLine(a, b, color.WithAlpha(fade * heat * 0.8f));
                h.DrawCircle(b, 0.018f, color.WithAlpha(fade * heat * 0.55f));
            }

            if (!cut.Active)
                continue;

            var tip = Point(progress);
            var pulse = 0.85f + 0.15f * MathF.Sin(seconds * 12f);
            h.DrawCircle(tip, 0.14f, color.WithAlpha(0.12f * pulse));
            h.DrawCircle(tip, 0.075f, color.WithAlpha(0.35f * pulse));
            h.DrawCircle(tip, 0.027f, Pale.WithAlpha(0.95f));

            // Deterministic short-lived sparks avoid per-frame allocations and network traffic.
            for (var i = 0; i < 4; i++)
            {
                var phase = (seconds * 2.8f + i * 0.247f) % 1f;
                var angle = i * 2.4f + MathF.Floor(seconds * 2.8f + i * 0.247f) * 1.7f;
                var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                var pos = tip + direction * (phase * 0.18f) - new Vector2(0f, phase * phase * 0.06f);
                h.DrawLine(pos, pos - direction * 0.025f, Pale.WithAlpha((1f - phase) * 0.85f));
            }
        }
    }
}

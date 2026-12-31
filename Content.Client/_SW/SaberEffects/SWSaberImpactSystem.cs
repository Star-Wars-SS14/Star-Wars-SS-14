using Content.Shared._SW.SaberEffects;
using Robust.Client.Graphics;
using Robust.Shared.Timing;

namespace Content.Client._SW.SaberEffects;

public sealed partial class SWSaberImpactSystem : EntitySystem
{
    [Dependency] private SWSaberMotionSystem _motion = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IGameTiming _timing = default!;
    private SWSaberImpactOverlay _overlay = default!;
    public override void Initialize()
    {
        base.Initialize();
        _overlay = new SWSaberImpactOverlay(EntityManager, _timing);
        _overlays.AddOverlay(_overlay);
        SubscribeNetworkEvent<SWSaberImpactEvent>(OnImpact);
    }
    public override void Shutdown()
    {
        _overlays.RemoveOverlay(_overlay);
        base.Shutdown();
    }
    private void OnImpact(SWSaberImpactEvent ev)
    {
        if (!TryGetEntity(ev.Position.NetEntity, out _)) return;
        var coords = GetCoordinates(ev.Position);
        if (!coords.IsValid(EntityManager) || !float.IsFinite(coords.X) || !float.IsFinite(coords.Y)) return;
        var incoming = ev.Incoming.ToVec();
        if (ev.Weapon is { } weapon && TryGetEntity(weapon, out var owner))
        {
            var toward = ev.Kind == SWSaberImpactKind.Strike ? incoming : -incoming;
            _motion.Impact(owner.Value, toward.ToWorldAngle(), ev.Kind != SWSaberImpactKind.Strike);
        }
        if (ev.OtherWeapon is { } other && TryGetEntity(other, out var attacker))
            _motion.Impact(attacker.Value, incoming.ToWorldAngle(), true);
        _overlay.Add(coords, ev.Incoming, ev.Outgoing, ev.Kind, ev.Color, ev.OtherColor);
    }
}

using Content.Shared._SW.SaberEffects;
using Robust.Client.Graphics;
using Robust.Shared.Timing;

namespace Content.Client._SW.SaberEffects;

public sealed partial class SWSaberImpactSystem : EntitySystem
{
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
        _overlay.Add(coords, ev.Incoming, ev.Outgoing, ev.Kind, ev.Color, ev.OtherColor);
    }
}

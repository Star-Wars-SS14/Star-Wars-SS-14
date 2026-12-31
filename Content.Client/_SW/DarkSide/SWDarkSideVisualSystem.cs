using Content.Client.Body;
using Content.Client.Eye.Blinking;
using Content.Shared.Eye.Blinking;
using Content.Shared._SW.DarkSide;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Preferences.Loadouts;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._SW.DarkSide;

[RegisterComponent]
public sealed partial class SWDarkSidePreviewComponent : Component
{
    public ProtoId<LoadoutPrototype>? Style;
}

public sealed partial class SWDarkSideVisualSystem : EntitySystem
{
    [Dependency] private BodySystem _body = default!;
    [Dependency] private VisualBodySystem _visual = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private ClientEyeBlinkingSystem _blinking = default!;

    private const string FaceLayer = "SWDarkSideFace";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWDarkSideCorruptionComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<SWDarkSideCorruptionComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<SWDarkSideCorruptionComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<VisualOrganComponent, BodyRelayedEvent<SWRefreshDarkSideEvent>>(OnRefresh);
        SubscribeLocalEvent<VisualOrganMarkingsComponent, BodyRelayedEvent<SWRefreshDarkSideEvent>>(OnMarkingsRefresh);
        SubscribeLocalEvent<EyeBlinkingComponent, BodyRelayedEvent<SWRefreshDarkSideEvent>>(OnBlinkingRefresh);
        SubscribeLocalEvent<VisualOrganComponent, BodyRelayedEvent<HumanoidLayerVisibilityChangedEvent>>(OnVisibility);

    }

    public void ApplyPreview(EntityUid dummy, ProtoId<LoadoutPrototype>? style)
    {
        EnsureComp<SWDarkSidePreviewComponent>(dummy).Style = style;
        Refresh(dummy);
    }

    public SWDarkSideStyle? GetStyle(EntityUid uid)
    {
        var id = TryComp<SWDarkSidePreviewComponent>(uid, out var preview)
            ? preview.Style
            : CompOrNull<SWDarkSideCorruptionComponent>(uid)?.Style;
        return id != null && ProtoMan.TryIndex(id.Value, out var proto) ? proto.SWDarkSide : null;
    }

    private void OnStartup(Entity<SWDarkSideCorruptionComponent> ent, ref ComponentStartup args) => Refresh(ent);
    private void OnState(Entity<SWDarkSideCorruptionComponent> ent, ref AfterAutoHandleStateEvent args) => Refresh(ent);

    private void OnShutdown(Entity<SWDarkSideCorruptionComponent> ent, ref ComponentShutdown args)
    {
        Refresh(ent, true);
    }

    private void Refresh(EntityUid uid, bool clear = false)
    {
        if (!TryComp<BodyComponent>(uid, out var body))
            return;
        var ev = new SWRefreshDarkSideEvent(clear);
        _body.RelayEvent((uid, body), ref ev);
    }

    private void OnRefresh(Entity<VisualOrganComponent> ent, ref BodyRelayedEvent<SWRefreshDarkSideEvent> args)
    {
        _visual.RefreshDarkSideOrgan(ent, args.Body, args.Args.Clear);
    }

    private void OnMarkingsRefresh(Entity<VisualOrganMarkingsComponent> ent, ref BodyRelayedEvent<SWRefreshDarkSideEvent> args)
    {
        _visual.RefreshDarkSideMarkings(ent, args.Body, args.Args.Clear);
    }
    private void OnBlinkingRefresh(Entity<EyeBlinkingComponent> ent, ref BodyRelayedEvent<SWRefreshDarkSideEvent> args)
    {
        _blinking.SWRefreshEyelids(ent, args.Body, args.Args.Clear);
    }

    private void OnVisibility(Entity<VisualOrganComponent> ent, ref BodyRelayedEvent<HumanoidLayerVisibilityChangedEvent> args)
    {
        if (args.Args.Layer != HumanoidVisualLayers.Head || !_visual.IsDarkSideHead(ent))
            return;
        if (_sprite.LayerMapTryGet(args.Body.Owner, FaceLayer, out var index, false))
            _sprite.LayerSetVisible(args.Body.Owner, index, args.Args.Visible);
    }

    public void RemoveFace(EntityUid uid)
    {
        if (!_sprite.LayerMapTryGet(uid, FaceLayer, out var index, false))
            return;
        _sprite.LayerMapRemove(uid, FaceLayer);
        _sprite.RemoveLayer(uid, index);
    }

    public void ApplyFace(EntityUid uid, int headIndex, string? state)
    {
        RemoveFace(uid);
        if (state == null || !_sprite.TryGetLayer(uid, headIndex, out var head, false))
            return;
        var index = _sprite.AddRsiLayer(uid, state, new ResPath("_SW/Mobs/Markings/dark_side.rsi"), headIndex + 1);
        _sprite.LayerMapSet(uid, FaceLayer, index);
        _sprite.LayerSetVisible(uid, index, head.Visible);
    }
}

[ByRefEvent]
public readonly record struct SWRefreshDarkSideEvent(bool Clear);

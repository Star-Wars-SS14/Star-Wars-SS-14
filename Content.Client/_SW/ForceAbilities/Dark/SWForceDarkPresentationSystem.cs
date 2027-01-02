using System.Numerics;
using Content.Shared._SW.ForceAbilities;
using Robust.Client.Audio;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared;
using Robust.Shared.Audio;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._SW.ForceAbilities;

public sealed partial class SWForceDarkPresentationSystem : EntitySystem
{
    private static readonly SoundPathSpecifier Beat = new("/Audio/Effects/Footsteps/largethud.ogg");

    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;

    private EntityUid? _fearListener;
    private TimeSpan _nextBeat;
    private bool _secondBeat;
    private bool _muffled;

    public override void Initialize()
    {
        _overlays.AddOverlay(new SWForceFearOverlay(EntityManager, _player, _prototypes));
    }

    public override void Shutdown()
    {
        SetMuffled(false);
        _overlays.RemoveOverlay<SWForceFearOverlay>();
    }

    public override void FrameUpdate(float frameTime)
    {
        var listener = _player.LocalEntity;
        SetMuffled(HasComp<SWForceMuffledComponent>(listener));
        if (!HasComp<SWForceFearedComponent>(listener))
        {
            _fearListener = null;
            return;
        }

        if (_fearListener != listener)
        {
            _fearListener = listener;
            _nextBeat = _timing.RealTime;
            _secondBeat = false;
        }

        if (_timing.RealTime < _nextBeat)
            return;

        var parameters = AudioParams.Default.WithPitchScale(_secondBeat ? 0.48f : 0.55f)
            .WithVolume(_secondBeat ? -18f : -13f);
        _audio.PlayGlobal(Beat, Filter.Local(), false, parameters);
        _nextBeat = _timing.RealTime + TimeSpan.FromSeconds(_secondBeat ? 0.52 : 0.15);
        _secondBeat = !_secondBeat;
    }

    private void SetMuffled(bool muffled)
    {
        if (_muffled == muffled)
            return;

        _muffled = muffled;
        if (muffled)
            _audio.GetOcclusionOverride += GetMuffledOcclusion;
        else
            _audio.GetOcclusionOverride -= GetMuffledOcclusion;
    }

    private float GetMuffledOcclusion(MapCoordinates listener, Vector2 delta, float distance, EntityUid? ignored)
    {
        const float muffledOcclusion = 2f;
        if (distance <= 0.1f)
            return muffledOcclusion;

        var ray = new CollisionRay(listener.Position, delta / distance, _audio.OcclusionCollisionMask);
        var length = MathF.Min(distance, _config.GetCVar(CVars.AudioRaycastLength));
        return muffledOcclusion + _physics.IntersectRayPenetration(listener.MapId, ray, length, ignored);
    }
}

public sealed partial class SWForceFearOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> CircleMaskShader = "GradientCircleMask";

    private readonly IEntityManager _entities;
    private readonly IPlayerManager _player;
    private readonly ShaderInstance _shader;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public SWForceFearOverlay(IEntityManager entities, IPlayerManager player, IPrototypeManager prototypes)
    {
        _entities = entities;
        _player = player;
        _shader = prototypes.Index(CircleMaskShader).InstanceUnique();
        _shader.SetParameter("time", 0f);
        _shader.SetParameter("color", new Vector3(0.10f, 0.008f, 0.016f));
        _shader.SetParameter("darknessAlphaOuter", 1f);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var player = _player.LocalEntity;
        if (!_entities.HasComponent<SWForceFearedComponent>(player) ||
            !_entities.TryGetComponent(player, out EyeComponent? eye) || args.Viewport.Eye != eye.Eye)
            return;

        var center = eye.Eye.Position.Position;
        var pixelsPerTile = Vector2.Distance(args.Viewport.WorldToLocal(center),
            args.Viewport.WorldToLocal(center + Vector2.UnitX));
        _shader.SetParameter("innerCircleRadius", 2.45f * pixelsPerTile);
        _shader.SetParameter("outerCircleRadius", 3f * pixelsPerTile);

        var handle = args.WorldHandle;
        handle.UseShader(_shader);
        handle.DrawRect(args.WorldAABB, Color.White);
        handle.UseShader(null);
    }
}

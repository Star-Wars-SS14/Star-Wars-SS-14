using System.Numerics;
using Content.Shared._SW.ZLevels;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Client._SW.ZLevels;

/// <summary>Composites a second, real map view into the aperture before surface sprites and FOV.</summary>
public sealed class SWZRiftRenderSystem : EntitySystem
{
    private static readonly ProtoId<ShaderPrototype> Unshaded = "unshaded";

    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly IClyde _clyde = default!;
    [Dependency] private readonly IOverlayManager _overlays = default!;
    [Dependency] private readonly IPlayerManager _player = default!;
    [Dependency] private readonly SharedMapSystem _maps = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    private readonly FixedEye _eye = new() { Zoom = Vector2.One, DrawLight = false, DrawFov = false };
    private IClydeViewport? _lower;
    private IClydeViewport? _surface;
    private Box2 _aperture;
    private ApertureOverlay _overlay = default!;

    public override void Initialize()
    {
        _overlay = new ApertureOverlay(this);
        _overlays.AddOverlay(_overlay);
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay(_overlay);
        _lower?.Dispose();
        _lower = null;
        base.Shutdown();
    }

    // Run before the surface pass, never recursively inside Clyde's world overlay pass.
    public void Prepare(IClydeViewport surface)
    {
        _surface = null;
        if (surface.Eye is not { } surfaceEye ||
            _player.LocalEntity is not { } viewer ||
            !_maps.TryGetMap(surfaceEye.Position.MapId, out var map) ||
            !TryComp<SWZRiftComponent>(map, out var rift) ||
            !TryGetEntity(rift.LowerMap, out var lower) ||
            !TryComp<MapComponent>(lower, out var lowerMap) ||
            (MetaData(lower.Value).Flags & MetaDataFlags.Detached) != 0)
            return;

        var at = _transform.GetMapCoordinates(viewer);
        var bounds = rift.Aperture;
        var nearest = Vector2.Clamp(at.Position, bounds.BottomLeft, bounds.TopRight);
        if (at.MapId != surfaceEye.Position.MapId ||
            Vector2.DistanceSquared(at.Position, nearest) > SWZRiftComponent.ViewRange * SWZRiftComponent.ViewRange)
            return;

        var size = new Vector2i((int) (bounds.Width * EyeManager.PixelsPerMeter),
            (int) (bounds.Height * EyeManager.PixelsPerMeter));
        if (size.X is <= 0 or > 256 || size.Y is <= 0 or > 256)
            return;
        if (_lower?.Size != size)
        {
            _lower?.Dispose();
            _lower = _clyde.CreateViewport(size, nameof(SWZRiftRenderSystem));
            _lower.AutomaticRender = false;
            _lower.ClearColor = Color.FromHex("#14101B");
            _lower.Eye = _eye;
        }

        _eye.Position = new MapCoordinates(bounds.Center, lowerMap.MapId);
        _lower.Render();
        _aperture = bounds;
        _surface = surface;
    }

    public void Finish() => _surface = null;

    private sealed class ApertureOverlay(SWZRiftRenderSystem system) : Overlay
    {
        public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities;

        protected override void Draw(in OverlayDrawArgs args)
        {
            if (system._surface != args.Viewport || system._lower is not { } lower)
                return;

            var bounds = system._aperture;
            var handle = args.WorldHandle;
            var previousShader = handle.GetShader();
            var previousTransform = handle.GetTransform();
            handle.SetTransform(Matrix3x2.Identity);
            // The depth preview is its own scene, not lit by lights on the upper floor.
            handle.UseShader(system._prototypes.Index(Unshaded).Instance());
            try
            {
                handle.DrawTextureRect(lower.RenderTarget.Texture, bounds, Color.FromHex("#B8A9C4"));
                var shade = Color.FromHex("#251820");
                const float edge = 2f / EyeManager.PixelsPerMeter;
                handle.DrawRect(new Box2(bounds.Left, bounds.Bottom, bounds.Right, bounds.Bottom + edge), shade);
                handle.DrawRect(new Box2(bounds.Left, bounds.Top - edge, bounds.Right, bounds.Top), shade);
                handle.DrawRect(new Box2(bounds.Left, bounds.Bottom, bounds.Left + edge, bounds.Top), shade);
                handle.DrawRect(new Box2(bounds.Right - edge, bounds.Bottom, bounds.Right, bounds.Top), shade);
            }
            finally
            {
                handle.UseShader(previousShader);
                handle.SetTransform(previousTransform);
            }
        }
    }
}

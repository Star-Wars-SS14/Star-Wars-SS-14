using System.Numerics;
using Content.Shared._SW.ZLevels;
using Content.Client.Light;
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
    [Dependency] private readonly IMapManager _mapManager = default!;
    [Dependency] private readonly IClyde _clyde = default!;
    [Dependency] private readonly IOverlayManager _overlays = default!;
    [Dependency] private readonly IPlayerManager _player = default!;
    [Dependency] private readonly SharedMapSystem _maps = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    private readonly FixedEye _eye = new() { Zoom = Vector2.One, DrawLight = true, DrawFov = false };
    private IClydeViewport? _lower;
    private IClydeViewport? _surface;
    private Box2 _aperture;
    private ApertureOverlay _overlay = default!;
    private RiftAmbientOverlay _ambient = default!;
    private RiftRimOverlay _rim = default!;
    private readonly bool[,] _open = new bool[8, 8];
    private readonly bool[,] _lowerFloor = new bool[8, 8];
    private int _width;
    private int _height;

    public override void Initialize()
    {
        _overlay = new ApertureOverlay(this);
        _overlays.AddOverlay(_overlay);
        _ambient = new RiftAmbientOverlay(this);
        _rim = new RiftRimOverlay(this);
        _overlays.AddOverlay(_ambient);
        _overlays.AddOverlay(_rim);
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay(_overlay);
        _overlays.RemoveOverlay(_ambient);
        _overlays.RemoveOverlay(_rim);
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

        // Match an integer surface supersample, bounded to 2x and 512 px per side.
        var scale = surface.RenderScale.X >= 2f && surface.RenderScale.Y >= 2f ? 2 : 1;
        var baseSize = new Vector2i((int) (bounds.Width * EyeManager.PixelsPerMeter),
            (int) (bounds.Height * EyeManager.PixelsPerMeter));
        if (baseSize.X is <= 0 or > 256 || baseSize.Y is <= 0 or > 256)
            return;
        var size = baseSize * scale;
        if (_lower?.Size != size)
        {
            _lower?.Dispose();
            _lower = _clyde.CreateViewport(size, nameof(SWZRiftRenderSystem));
            _lower.AutomaticRender = false;
            _lower.ClearColor = Color.Transparent;
            _lower.Eye = _eye;
        }

        _lower.RenderScale = new Vector2(scale, scale);
        _aperture = bounds;
        _width = (int) bounds.Width;
        _height = (int) bounds.Height;
        for (var y = 0; y < _height; y++)
        for (var x = 0; x < _width; x++)
        {
            var point = new Vector2(bounds.Left + x + 0.5f, bounds.Bottom + y + 0.5f);
            _open[x, y] = !HasFloor(surfaceEye.Position.MapId, point);
            _lowerFloor[x, y] = _open[x, y] && HasFloor(lowerMap.MapId, point);
        }
        _eye.Position = new MapCoordinates(bounds.Center, lowerMap.MapId);
        _lower.Render();
        _surface = surface;
    }

    private bool HasFloor(MapId map, Vector2 point) =>
        _mapManager.TryFindGridAt(map, point, out var gridUid, out var grid) &&
        _maps.TryGetTileRef(gridUid, grid, point, out var tile) && !tile.Tile.IsEmpty;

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
            // Lower image already contains its own light.
            handle.UseShader(system._prototypes.Index(Unshaded).Instance());
            try
            {
                var px = lower.Size.X / (float) system._width;
                var py = lower.Size.Y / (float) system._height;
                for (var y = 0; y < system._height; y++)
                for (var x = 0; x < system._width; x++)
                {
                    if (!system._open[x, y])
                        continue;
                    var cell = new Box2(bounds.Left + x, bounds.Bottom + y,
                        bounds.Left + x + 1, bounds.Bottom + y + 1);
                    var region = new UIBox2(x * px, (system._height - y - 1) * py,
                        (x + 1) * px, (system._height - y) * py);
                    handle.DrawTextureRectRegion(lower.RenderTarget.Texture, cell, Color.White, region);
                }
            }
            finally
            {
                handle.UseShader(previousShader);
                handle.SetTransform(previousTransform);
            }
        }
    }
    private sealed class RiftAmbientOverlay : Overlay
    {
        private readonly SWZRiftRenderSystem _system;
        public override OverlaySpace Space => OverlaySpace.BeforeLighting;
        public RiftAmbientOverlay(SWZRiftRenderSystem system)
        {
            _system = system;
            ZIndex = AfterLightTargetOverlay.ContentZIndex + 2;
        }

        protected override void Draw(in OverlayDrawArgs args)
        {
            if (args.Viewport != _system._lower || args.Viewport.Eye is not { } eye)
                return;
            var handle = args.WorldHandle;
            var previousShader = handle.GetShader();
            var previousTransform = handle.GetTransform();
            var viewport = args.Viewport;
            var lightScale = viewport.LightRenderTarget.Size / (Vector2) viewport.Size;
            var scale = viewport.RenderScale / (Vector2.One / lightScale);
            var worldBounds = args.WorldBounds.CalcBoundingBox();
            try
            {
                handle.RenderInRenderTarget(viewport.LightRenderTarget, () =>
                {
                    handle.SetTransform(viewport.LightRenderTarget.GetWorldToLocalMatrix(eye, scale));
                    handle.UseShader(_system._prototypes.Index(Unshaded).Instance());
                    handle.DrawRect(worldBounds, Color.White.WithAlpha(0.16f));
                }, null);
            }
            finally
            {
                handle.UseShader(previousShader);
                handle.SetTransform(previousTransform);
            }
        }
    }

    private sealed class RiftRimOverlay : Overlay
    {
        private readonly SWZRiftRenderSystem _system;
        public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities;
        public RiftRimOverlay(SWZRiftRenderSystem system) => _system = system;

        protected override void Draw(in OverlayDrawArgs args)
        {
            if (args.Viewport != _system._lower)
                return;
            var handle = args.WorldHandle;
            var previousShader = handle.GetShader();
            var previousTransform = handle.GetTransform();
            handle.SetTransform(Matrix3x2.Identity);
            handle.UseShader(_system._prototypes.Index(Unshaded).Instance());
            try
            {
                var bounds = _system._aperture;
                const float unit = 1f / EyeManager.PixelsPerMeter;
                for (var y = 0; y < _system._height; y++)
                for (var x = 0; x < _system._width; x++)
                {
                    if (!_system._open[x, y] || !_system._lowerFloor[x, y])
                        continue;
                    var l = bounds.Left + x;
                    var b = bounds.Bottom + y;
                    if (y == _system._height - 1 || !_system._open[x, y + 1])
                    {
                        // A narrow lit face and its shadow suggest the depth of the cut.
                        handle.DrawRect(new Box2(l, b + 1 - 2 * unit, l + 1, b + 1),
                            Color.FromHex("#BDA88C").WithAlpha(0.55f));
                        handle.DrawRect(new Box2(l, b + 1 - 4 * unit, l + 1, b + 1 - 2 * unit),
                            Color.Black.WithAlpha(0.32f));
                    }
                    for (var i = 0; i < 2; i++)
                    {
                        var c = Color.Black.WithAlpha(i == 0 ? 0.32f : 0.14f);
                        var d = i * unit;
                        if (x == 0 || !_system._open[x - 1, y])
                            handle.DrawRect(new Box2(l + d, b, l + d + unit, b + 1), c);
                        if (x == _system._width - 1 || !_system._open[x + 1, y])
                            handle.DrawRect(new Box2(l + 1 - d - unit, b, l + 1 - d, b + 1), c);
                        if (y == 0 || !_system._open[x, y - 1])
                            handle.DrawRect(new Box2(l, b + d, l + 1, b + d + unit), c);
                    }
                }
            }
            finally
            {
                handle.UseShader(previousShader);
                handle.SetTransform(previousTransform);
            }
        }
    }
}

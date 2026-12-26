using System.Numerics;
using Content.Client.Light;
using Content.Shared._SW.ZLevels;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Client._SW.ZLevels;

/// <summary>Composites lower map views into visible openings before surface sprites and FOV.</summary>
public sealed partial class SWZRiftRenderSystem : EntitySystem
{
    private static readonly ProtoId<ShaderPrototype> Unshaded = "unshaded";
    private static readonly ProtoId<ShaderPrototype> DepthShader = "SWZRiftDepth";
    private const int MaxCells = 8;

    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;

    private sealed class Layer
    {
        public readonly FixedEye Eye = new() { Zoom = Vector2.One, DrawLight = true, DrawFov = false };
        public readonly bool[,] Open = new bool[MaxCells, MaxCells];
        public readonly float[] Rows = new float[MaxCells];
        public IClydeViewport? Viewport;
        public ShaderInstance? Shader;
        public Vector2 Center;
    }

    private readonly Layer[] _layers = new Layer[SWZRiftComponent.MaxViewDepth];
    private readonly HashSet<EntityUid> _visited = new();
    private IClydeViewport? _surface;
    private Box2 _aperture;
    private int _width;
    private int _height;
    private int _layerCount;
    private int _renderingLayer = -1;
    private ApertureOverlay _overlay = default!;
    private RiftAmbientOverlay _ambient = default!;

    public override void Initialize()
    {
        base.Initialize();
        for (var i = 0; i < _layers.Length; i++)
            _layers[i] = new Layer();
        _overlay = new ApertureOverlay(this);
        _ambient = new RiftAmbientOverlay(this);
        _overlays.AddOverlay(_overlay);
        _overlays.AddOverlay(_ambient);
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay(_overlay);
        _overlays.RemoveOverlay(_ambient);
        foreach (var layer in _layers)
        {
            layer.Viewport?.Dispose();
            layer.Shader?.Dispose();
        }
        base.Shutdown();
    }

    // Called outside Clyde's world overlay pass; never render a viewport recursively.
    public void Prepare(IClydeViewport surface)
    {
        _surface = null;
        _layerCount = 0;
        _renderingLayer = -1;
        if (surface.Eye is not { } surfaceEye || _player.LocalEntity is not { } viewer ||
            !_maps.TryGetMap(surfaceEye.Position.MapId, out var map) || map is not { } surfaceMap ||
            !TryComp<SWZRiftComponent>(map, out var firstRift))
            return;

        var origin = _transform.GetMapCoordinates(viewer);
        var bounds = firstRift.Aperture;
        var nearest = Vector2.Clamp(origin.Position, bounds.BottomLeft, bounds.TopRight);
        if (origin.MapId != surfaceEye.Position.MapId ||
            Vector2.DistanceSquared(origin.Position, nearest) > SWZRiftComponent.ViewRange * SWZRiftComponent.ViewRange)
            return;

        var width = (int)bounds.Width;
        var height = (int)bounds.Height;
        if (width is <= 0 or > MaxCells || height is <= 0 or > MaxCells ||
            width != bounds.Width || height != bounds.Height)
            return;

        var scale = surface.RenderScale.X >= 2f && surface.RenderScale.Y >= 2f ? 2 : 1;
        var size = new Vector2i(width * EyeManager.PixelsPerMeter, height * EyeManager.PixelsPerMeter) * scale;
        _aperture = bounds;
        _width = width;
        _height = height;
        _visited.Clear();
        _visited.Add(surfaceMap);
        var currentMap = surfaceEye.Position.MapId;
        var rift = firstRift;

        for (var depth = 0; depth < _layers.Length; depth++)
        {
            if (!TryGetEntity(rift.LowerMap, out var lower) ||
                !_visited.Add(lower.Value) || !TryComp<MapComponent>(lower, out var lowerMap) ||
                (MetaData(lower.Value).Flags & MetaDataFlags.Detached) != 0)
                break;

            var layer = _layers[depth];
            var any = false;
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    var point = new Vector2(bounds.Left + x + 0.5f, bounds.Bottom + y + 0.5f);
                    var visible = (depth == 0 || _layers[depth - 1].Open[x, y]) &&
                                  rift.Aperture.Contains(point) && !HasFloor(currentMap, point);
                    if (visible)
                        visible = _interaction.InRangeUnobstructed(new MapCoordinates(origin.Position, currentMap),
                            new MapCoordinates(point, currentMap), SWZRiftComponent.ViewRange,
                            CollisionGroup.Opaque, entity => entity == viewer ||
                                (currentMap != origin.MapId && HasComp<MobStateComponent>(entity)));
                    layer.Open[x, y] = visible;
                    any |= visible;
                }
            if (!any)
                break;

            if (layer.Viewport?.Size != size)
            {
                layer.Viewport?.Dispose();
                layer.Viewport = _clyde.CreateViewport(size, nameof(SWZRiftRenderSystem));
                layer.Viewport.AutomaticRender = false;
                layer.Viewport.ClearColor = Color.Transparent;
                layer.Viewport.Eye = layer.Eye;
            }
            layer.Shader ??= _prototypes.Index(DepthShader).InstanceUnique();
            layer.Viewport.RenderScale = new Vector2(scale, scale);
            layer.Eye.Position = new MapCoordinates(bounds.Center, lowerMap.MapId);
            var left = MathF.Max(bounds.Left, rift.Aperture.Left);
            var right = MathF.Min(bounds.Right, rift.Aperture.Right);
            var bottom = MathF.Max(bounds.Bottom, rift.Aperture.Bottom);
            var top = MathF.Min(bounds.Top, rift.Aperture.Top);
            layer.Center = new Vector2(((left + right) * 0.5f - bounds.Left) / bounds.Width,
                ((bottom + top) * 0.5f - bounds.Bottom) / bounds.Height);
            _layerCount++;

            currentMap = lowerMap.MapId;
            if (!TryComp<SWZRiftComponent>(lower, out rift))
                break;
        }
        if (_layerCount == 0)
            return;

        // Build every mask before rendering, then render back-to-front outside
        // Clyde's overlay pass. An intermediate overlay consumes only an already
        // rendered viewport and is itself followed by its map's entity pass.
        try
        {
            for (var depth = _layerCount - 1; depth >= 0; depth--)
            {
                ConfigureShader(depth);
                _renderingLayer = depth;
                _layers[depth].Viewport!.Render();
            }
            _surface = surface;
        }
        finally
        {
            _renderingLayer = -1;
        }
    }

    private void ConfigureShader(int depth)
    {
        // WorldTextureBoundsToUV flips the region, so shader UV row zero is world bottom.
        var layer = _layers[depth];
        var rows = layer.Rows;
        Array.Clear(rows);
        var shader = layer.Shader!;
        for (var y = 0; y < _height; y++)
            for (var x = 0; x < _width; x++)
                if (layer.Open[x, y])
                    rows[y] += 1 << x;
        shader.SetParameter("maskA", new Vector4(rows[0], rows[1], rows[2], rows[3]));
        shader.SetParameter("maskB", new Vector4(rows[4], rows[5], rows[6], rows[7]));
        shader.SetParameter("cells", new Vector2(_width, _height));
        shader.SetParameter("depthCenter", layer.Center);
        shader.SetParameter("depthScale", 0.9f);
        shader.SetParameter("darkness", 0.86f);
        shader.SetParameter("blurRadius", layer.Viewport!.RenderScale.X);
    }

    private bool HasFloor(MapId map, Vector2 point) =>
        _maps.TryFindGridAt(map, point, out var gridUid, out var grid) &&
        _maps.TryGetTileRef(gridUid, grid, point, out var tile) && !tile.Tile.IsEmpty;

    public void Finish() => _surface = null;

    private sealed class ApertureOverlay(SWZRiftRenderSystem system) : Overlay
    {
        public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities;

        protected override void Draw(in OverlayDrawArgs args)
        {
            var depth = system._surface == args.Viewport ? 0 :
                system._renderingLayer >= 0 && system._layers[system._renderingLayer].Viewport == args.Viewport
                    ? system._renderingLayer + 1 : -1;
            if (depth < 0 || depth >= system._layerCount)
                return;
            var handle = args.WorldHandle;
            var previousShader = handle.GetShader();
            var previousTransform = handle.GetTransform();
            handle.SetTransform(Matrix3x2.Identity);
            try
            {
                var bounds = system._aperture;
                {
                    var layer = system._layers[depth];
                    var viewport = layer.Viewport!;
                    var px = viewport.Size.X / (float)system._width;
                    var py = viewport.Size.Y / (float)system._height;
                    handle.UseShader(layer.Shader);
                    for (var y = 0; y < system._height; y++)
                        for (var x = 0; x < system._width; x++)
                        {
                            if (!layer.Open[x, y])
                                continue;
                            var cell = new Box2(bounds.Left + x, bounds.Bottom + y,
                                bounds.Left + x + 1, bounds.Bottom + y + 1);
                            var region = new UIBox2(x * px, (system._height - y - 1) * py,
                                (x + 1) * px, (system._height - y) * py);
                            handle.DrawTextureRectRegion(viewport.RenderTarget.Texture, cell, Color.White, region);
                        }
                }

                // This rim belongs to the current map. Deeper rims are naturally
                // transformed when this viewport is projected into the one above.
                handle.UseShader(system._prototypes.Index(Unshaded).Instance());
                var open = system._layers[depth].Open;
                const float unit = 1f / EyeManager.PixelsPerMeter;
                for (var y = 0; y < system._height; y++)
                    for (var x = 0; x < system._width; x++)
                    {
                        if (!open[x, y])
                            continue;
                        var l = bounds.Left + x;
                        var b = bounds.Bottom + y;
                        var c = Color.Black.WithAlpha(0.42f);
                        if (x == 0 || !open[x - 1, y])
                            handle.DrawRect(new Box2(l, b, l + unit, b + 1), c);
                        if (x == system._width - 1 || !open[x + 1, y])
                            handle.DrawRect(new Box2(l + 1 - unit, b, l + 1, b + 1), c);
                        if (y == 0 || !open[x, y - 1])
                            handle.DrawRect(new Box2(l, b, l + 1, b + unit), c);
                        if (y == system._height - 1 || !open[x, y + 1])
                            handle.DrawRect(new Box2(l, b + 1 - unit, l + 1, b + 1), c);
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
            var isLower = false;
            for (var i = 0; i < _system._layerCount; i++)
                isLower |= args.Viewport == _system._layers[i].Viewport;
            if (!isLower || args.Viewport.Eye is not { } eye)
                return;
            var handle = args.WorldHandle;
            var previousShader = handle.GetShader();
            var previousTransform = handle.GetTransform();
            var viewport = args.Viewport;
            var lightScale = viewport.LightRenderTarget.Size / (Vector2)viewport.Size;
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
}

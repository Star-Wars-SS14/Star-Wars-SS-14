using System.Linq;
using System.Numerics;
using Content.Shared._SW.Artillery;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Placement;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Enums;
using Robust.Shared.Input;
using Robust.Shared.Input.Binding;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Network.Messages;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Client._SW.Artillery;

/// <summary>Intercepts placement before the ordinary editor can place a marker on mouse-up.</summary>
public sealed partial class SWAirstrikePlacementSystem : EntitySystem
{
    [Dependency] private IPlacementManager _placement = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IClientNetManager _net = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _maps = default!;

    private EntityCoordinates? _start;
    private PlacementMode? _mode;
    private PlacementInformation? _permission;
    private EntityUid? _actor;
    private IClydeWindow? _window;

    private bool TryStrike(PlacementInformation? info, out SWAirstrikeComponent? strike)
    {
        strike = null;
        return info is { IsTile: false, EntityType: { } id }
            && ProtoMan.TryIndex<EntityPrototype>(id, out var prototype)
            && prototype.TryGetComponent(out strike, EntityManager.ComponentFactory);
    }

    private bool IsStrike(PlacementInformation? info) => TryStrike(info, out _);
    private bool IsOurs => _placement.IsActive && !_placement.Eraser
        && (IsStrike(_placement.CurrentPermission) || _placement.CurrentMode is SWAirstrikePlacement);
    private bool SameSelection => _placement.IsActive && !_placement.Eraser
        && ReferenceEquals(_mode, _placement.CurrentMode)
        && ReferenceEquals(_permission, _placement.CurrentPermission)
        && _actor != null && _actor == _player.LocalSession?.AttachedEntity
        && _window?.IsFocused == true;
    private IViewportControl? CurrentViewport => _input.MouseScreenPosition.IsValid
        ? _ui.MouseGetControl(_input.MouseScreenPosition) as IViewportControl
        : null;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesOutsidePrediction = true;
        CommandBinds.Builder
            .BindBefore(EngineKeyFunctions.EditorPlaceObject, new PointerStateInputCmdHandler(Down, Up, true), typeof(PlacementManager))
            .BindBefore(EngineKeyFunctions.EditorCancelPlace, new PointerStateInputCmdHandler(Cancel, (s, c, u) => false, true), typeof(PlacementManager))
            .Register<SWAirstrikePlacementSystem>();
    }

    public override void Shutdown()
    {
        CommandBinds.Unregister<SWAirstrikePlacementSystem>();
        base.Shutdown();
    }

    private bool Down(ICommonSession? session, EntityCoordinates coords, EntityUid uid)
    {
        _start = null;
        if (!IsOurs)
            return false;
        var viewport = CurrentViewport;
        if (!IsStrike(_placement.CurrentPermission) || viewport?.Window?.IsFocused != true
            || _player.LocalSession?.AttachedEntity is not { } actor || !coords.IsValid(EntityManager))
            return true;
        var mapCoords = _transform.ToMapCoordinates(coords);
        if (!_maps.TryFindGridAt(mapCoords, out var grid, out _) || !HasComp<MapGridComponent>(grid))
            return true;
        _start = _transform.ToCoordinates(grid, mapCoords);
        _mode = _placement.CurrentMode;
        _permission = _placement.CurrentPermission;
        _actor = actor;
        _window = viewport.Window;
        return true;
    }

    private bool Up(ICommonSession? session, EntityCoordinates coords, EntityUid uid)
    {
        var handled = IsOurs || _start != null;
        var start = _start;
        _start = null;
        if (start == null || !SameSelection || !TryStrike(_permission, out var strike)
            || CurrentViewport?.Window != _window || !coords.IsValid(EntityManager)
            || !start.Value.IsValid(EntityManager)
            || _transform.GetMapId(coords.EntityId) != _transform.GetMapId(start.Value.EntityId))
            return handled;
        var end = _transform.ToCoordinates(start.Value.EntityId, _transform.ToMapCoordinates(coords));
        if (!TryCourse(start.Value, end, strike!.SignalFlare, out var direction))
            return true;
        _net.ClientSendMessage(new MsgPlacement
        {
            PlaceType = PlacementManagerMessage.RequestPlacement,
            Align = nameof(SWAirstrikePlacement),
            IsTile = false,
            EntityTemplateName = _permission!.EntityType!,
            NetCoordinates = EntityManager.GetNetCoordinates(start.Value),
            DirRcv = direction,
        });
        return true;
    }

    private bool Cancel(ICommonSession? session, EntityCoordinates coords, EntityUid uid)
    {
        _start = null;
        return false;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_start != null && (!SameSelection || !_input.GetKeyBindings(EngineKeyFunctions.EditorPlaceObject)
                .Any(binding => binding.State == BoundKeyState.Down)))
            _start = null;
    }

    private static bool TryCourse(EntityCoordinates start, EntityCoordinates end, bool signal, out Direction direction)
    {
        var delta = end.Position - start.Position;
        if (delta.LengthSquared() < 0.25f)
        {
            direction = Direction.East;
            return signal;
        }

        direction = delta.GetDir();
        return true;
    }

    public void DrawPreview(in OverlayDrawArgs args, EntityCoordinates cursor)
    {
        var signal = TryStrike(_placement.CurrentPermission, out var strike) && strike!.SignalFlare;
        if (signal && _start == null && CurrentViewport?.Window?.IsFocused == true
            && cursor.IsValid(EntityManager) && HasComp<MapGridComponent>(cursor.EntityId))
            args.WorldHandle.DrawCircle(_transform.ToMapCoordinates(cursor).Position, 0.3f, Color.Red);

        if (_start is not { } start || !SameSelection || !start.IsValid(EntityManager)
            || !cursor.IsValid(EntityManager)
            || _transform.GetMapId(start.EntityId) != _transform.GetMapId(cursor.EntityId))
            return;
        var origin = _transform.ToMapCoordinates(start).Position;
        if (signal)
            args.WorldHandle.DrawCircle(origin, 0.3f, Color.Red);
        var localCursor = _transform.ToCoordinates(start.EntityId, _transform.ToMapCoordinates(cursor));
        if (!TryCourse(start, localCursor, false, out var direction))
            return;
        var forward = _transform.GetWorldRotation(start.EntityId).RotateVec(direction.ToAngle().ToWorldVec());
        var side = new Vector2(-forward.Y, forward.X);
        var h = args.WorldHandle;
        var color = Color.Red;
        h.DrawLine(origin, origin + forward * 5f, color);
        h.DrawLine(origin + forward * 5f, origin + forward * 4f + side, color);
        h.DrawLine(origin + forward * 5f, origin + forward * 4f - side, color);
        if (signal)
            return;
        var a = origin - forward * 30f - side * 10f;
        var b = origin - forward * 30f + side * 10f;
        var c = origin + forward * 30f + side * 10f;
        var d = origin + forward * 30f - side * 10f;
        h.DrawLine(a, b, color); h.DrawLine(b, c, color); h.DrawLine(c, d, color); h.DrawLine(d, a, color);
    }
}

public sealed class SWAirstrikePlacement : PlacementMode
{
    private readonly SWAirstrikePlacementSystem _system;
    public SWAirstrikePlacement(PlacementManager manager) : base(manager)
    {
        _system = manager.EntityManager.System<SWAirstrikePlacementSystem>();
    }

    public override void AlignPlacementMode(ScreenCoordinates mouseScreen) => MouseCoords = ScreenToCursorGrid(mouseScreen);
    public override bool IsValidPosition(EntityCoordinates position) => false;
    public override void Render(in OverlayDrawArgs args) => _system.DrawPreview(args, MouseCoords);
}

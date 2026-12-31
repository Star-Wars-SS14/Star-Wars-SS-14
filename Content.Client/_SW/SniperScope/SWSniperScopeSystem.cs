using System.Numerics;
using Content.Client.CombatMode;
using Content.Client.Hands.Systems;
using Content.Client.Movement.Components;
using Content.Server._SW.GunPreparation;
using Content.Shared.Inventory.VirtualItem;
using Content.Client.Viewport;
using Content.Shared._SW.SniperScope;
using Content.Shared.Wieldable.Components;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._SW.SniperScope;

public sealed partial class SWSniperScopeSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private CombatModeSystem _combat = default!;
    private SWSniperScopeOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new SWSniperScopeOverlay(this);
        _overlays.AddOverlay(_overlay);
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay(_overlay);
        base.Shutdown();
    }

    public bool IsScopeVisible(in OverlayDrawArgs args) => _overlay.IsVisible(in args);

    public void ResetOffset(EntityUid item)
    {
        if (!TryComp<EyeCursorOffsetComponent>(item, out var offset))
            return;
        offset.CurrentPosition = Vector2.Zero;
        offset.TargetPosition = Vector2.Zero;
    }

    public bool CanUseScope(EntityUid item)
    {
        var player = _player.LocalEntity;
        return player != null && _hands.TryGetActiveItem(player.Value, out var active) && active == item &&
               CanUseScope(player.Value, item);
    }

    private bool CanUseScope(EntityUid player, EntityUid item)
    {
        if (!TryComp<SWGunWieldPreparationComponent>(item, out var prep) || !prep.Prepared ||
            !_combat.IsInCombatMode(player) || !HasComp<SWSniperScopeComponent>(item) ||
            !TryComp<WieldableComponent>(item, out var wield) || !wield.Wielded)
            return false;

        foreach (var held in _hands.EnumerateHeld(player))
        {
            if (held != item && TryComp<VirtualItemComponent>(held, out var virtualItem) &&
                virtualItem.BlockingEntity == item)
                return true;
        }
        return false;
    }

    public EntityUid? ScopedWeapon()
    {
        var player = _player.LocalEntity;
        if (player == null || !_hands.TryGetActiveItem(player.Value, out var item) || !CanUseScope(player.Value, item.Value))
            return null;
        return item;
    }
}

public sealed partial class SWSniperScopeOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> ScopeShader = "SWSniperScope";
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    private readonly SWSniperScopeSystem _system;
    private readonly ShaderInstance _shader;
    private EntityUid? _weapon;
    private float _opacity;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;
    public override bool RequestScreenTexture => true;

    public SWSniperScopeOverlay(SWSniperScopeSystem system)
    {
        IoCManager.InjectDependencies(this);
        _system = system;
        _shader = _prototypes.Index(ScopeShader).InstanceUnique();
        ZIndex = -100;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        var weapon = _system.ScopedWeapon();
        if (weapon == null || weapon != _weapon)
        {
            if (_weapon != null)
                _system.ResetOffset(_weapon.Value);
            _opacity = 0f;
        }
        _weapon = weapon;
        if (weapon != null)
            _opacity = Math.Min(1f, _opacity + args.DeltaSeconds / 0.20f);
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args) => IsVisible(in args);

    public bool IsVisible(in OverlayDrawArgs args)
    {
        if (_weapon == null || _system.ScopedWeapon() != _weapon || _opacity <= 0f ||
            !ReferenceEquals(args.ViewportControl, _eye.MainViewport) ||
            args.ViewportControl is not ScalingViewport viewport ||
            !_entities.TryGetComponent(_player.LocalEntity, out EyeComponent? eye) ||
            args.Viewport.Eye != eye.Eye)
            return false;

        var mouse = _input.MouseScreenPosition;
        if (viewport.Window == null || mouse.Window != viewport.Window.Id ||
            !ReferenceEquals(_ui.MouseGetControl(mouse), viewport))
            return false;

        // The render area can be letterboxed or extend beyond the control.
        var p = mouse.Position;
        var origin = (Vector2) args.ViewportBounds.TopLeft;
        var size = (Vector2) args.ViewportBounds.Size;
        var controlOrigin = viewport.GlobalPixelPosition;
        var controlSize = (Vector2) viewport.PixelSize;
        return InsidePixelBounds(p, origin, size) && InsidePixelBounds(p, controlOrigin, controlSize);
    }

    private static bool InsidePixelBounds(Vector2 p, Vector2 origin, Vector2 size) =>
        p.X >= origin.X && p.Y >= origin.Y && p.X < origin.X + size.X && p.Y < origin.Y + size.Y;

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null || args.ViewportControl is not ScalingViewport viewport)
            return;

        var bounds = args.ViewportBounds;
        var origin = (Vector2) bounds.TopLeft;
        var size = (Vector2) bounds.Size;
        if (size.X <= 0f || size.Y <= 0f)
            return;

        _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
        _shader.SetParameter("scopeCenter", _input.MouseScreenPosition.Position);
        _shader.SetParameter("viewOrigin", origin);
        _shader.SetParameter("viewSize", size);
        _shader.SetParameter("scopeRadius", Math.Min(viewport.PixelSize.X, viewport.PixelSize.Y) * 0.30f);
        _shader.SetParameter("opacity", _opacity);
        if (_weapon != null && _entities.TryGetComponent<SWSniperScopeComponent>(_weapon, out var scope))
            _shader.SetParameter("scopeStyle", (float) scope.Style);
        var handle = args.ScreenHandle;
        handle.UseShader(_shader);
        handle.DrawRect(UIBox2.FromDimensions(origin, size), Color.White);
        handle.UseShader(null);
    }
}

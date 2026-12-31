using Content.Client.UserInterface.Screens;
using Content.Shared.CCVar;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.Configuration;

namespace Content.Client._SW.UserInterface.Hud;

/// <summary>Puts the HUD's metal on the standard game screen, between the world and the widgets.</summary>
public sealed partial class SWHudStyleUIController : UIController
{
    [Dependency] private IConfigurationManager _cfg = default!;

    public override void Initialize()
    {
        base.Initialize();
        UIManager.OnScreenChanged += OnScreenChanged;
        LeaveBaseLooks();
        _cfg.OnValueChanged(SWVars.HudStyle, _ => UpdateDecor());
    }

    // Existing preferences belong to the player. Only invalid values need migration.
    private void LeaveBaseLooks()
    {
        var style = _cfg.GetCVar(SWVars.HudStyle);
        if (style is "light" or "console" || SWVars.IsVanillaHud(style))
            return;

        _cfg.SetCVar(SWVars.HudStyle, "console");
        _cfg.SaveToFile();
    }

    private SWHudDecor? _decor;

    private void UpdateDecor()
    {
        var vanilla = SWVars.IsVanillaHud(_cfg.GetCVar(SWVars.HudStyle));

        // Both SW looks use the same live decoration; keep its original snapshots across changes.
        if (!vanilla &&
            _decor is { Disposed: false } && ReferenceEquals(_decor.Parent, UIManager.ActiveScreen))
            return;

        _decor?.Restore();
        _decor?.Dispose();
        _decor = null;
        UIManager.GetUIController<SWTerminalStyleUIController>().ApplyHandAccent();

        if (vanilla || UIManager.ActiveScreen is not DefaultGameScreen screen)
            return;

        _decor = new SWHudDecor(screen);
        screen.AddChild(_decor);
        LayoutContainer.SetAnchorPreset(_decor, LayoutContainer.LayoutPreset.Wide);
        _decor.SetPositionInParent(1);
    }

    private void OnScreenChanged((UIScreen? Old, UIScreen? New) screens)
    {
        UpdateDecor();
    }
}

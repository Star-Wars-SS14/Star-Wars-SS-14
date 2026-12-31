using System.Linq;
using Content.Client.Lobby;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Hands.Controls;
using Content.Client.UserInterface.Systems.Hotbar.Widgets;
using Content.Shared._SW.TaskSystem;
using Content.Shared._SW.UserInterface;
using Content.Shared.CCVar;
using Robust.Client.ResourceManagement;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.CustomControls;
using Robust.Client.UserInterface.Themes;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Client._SW.UserInterface;

/// <summary>
/// Puts the SW rules after the Nanotrasen ones, and follows the <c>sw.ui_terminal</c> cvar without a restart.
/// </summary>
public sealed partial class SWTerminalStyleUIController : UIController
{
    private const string TerminalTheme = "SWTerminalTheme";
    private const string MinimalistTheme = "SS14MinimalistTheme";
    private const string HandPanelOutline = "HighlightPanel";

    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IResourceCache _res = default!;
    [Dependency] private IStateManager _state = default!;
    [Dependency] private IStylesheetManager _sheets = default!;

    private readonly Dictionary<string, Stylesheet> _terminal = new();
    private readonly Dictionary<Control, (string Accent, Stylesheet? Original, Stylesheet? Applied)> _ownerWindows = new();
    private readonly Dictionary<Control, (string Name, string? Original, string? Applied)> _ownerTitles = new();
    private Stylesheet? _plain;
    private bool _vanillaApplied;
    private string _playerAccent = SWTerminalStyle.NeutralAccent;

    private bool UsesVanillaHud => SWVars.IsVanillaHud(_cfg.GetCVar(SWVars.HudStyle));

    public override void Initialize()
    {
        base.Initialize();

        // Initialize runs before the sheets exist, and the first state starts after them, before its first frame.
        _state.OnStateChanged += OnStateChanged;
        _cfg.OnValueChanged(SWVars.UITerminal, _ => Apply());
        _cfg.OnValueChanged(SWVars.UIPlayerAccent, _ => Apply());
        _cfg.OnValueChanged(CVars.InterfaceTheme, _ => Apply());
        _cfg.OnValueChanged(SWVars.HudStyle, _ => Apply());
    }

    /// <summary>
    /// Gives a console's window the accent of the console's faction, whoever opened it.
    /// </summary>
    public void ApplyOwnerAccent(Control window, EntityUid owner)
    {
        if (!EntityManager.TryGetComponent<SWConsoleFactionComponent>(owner, out var console))
            return;

        _ownerWindows[window] = (SWTerminalStyle.AccentOf(console.Faction), window.Stylesheet, null);
        if (GetFactionName(console.Faction) is { } name && window is DefaultWindow or FancyWindow)
            _ownerTitles[window] = (name, GetTitle(window), null);
        UpdateOwnerAccent(window);
    }

    private static string? GetTitle(Control window) => window switch
    {
        DefaultWindow defaultWindow => defaultWindow.Title,
        FancyWindow fancyWindow => fancyWindow.Title,
        _ => null,
    };

    private static void SetTitle(Control window, string? title)
    {
        if (window is DefaultWindow defaultWindow)
            defaultWindow.Title = title;
        else if (window is FancyWindow fancyWindow)
            fancyWindow.Title = title;
    }

    private void UpdateOwnerTitle(Control window, bool enabled)
    {
        if (!_ownerTitles.TryGetValue(window, out var entry))
            return;

        var current = GetTitle(window);
        if (entry.Applied != null && !string.Equals(current, entry.Applied))
            entry = (entry.Name, current, null);

        if (!enabled)
        {
            if (entry.Applied != null)
                SetTitle(window, entry.Original);
            _ownerTitles[window] = (entry.Name, GetTitle(window), null);
            return;
        }

        var original = entry.Applied == null ? current : entry.Original;
        var title = Loc.GetString("sw-terminal-owner-title", ("title", original ?? string.Empty), ("faction", entry.Name));
        SetTitle(window, title);
        _ownerTitles[window] = (entry.Name, original, title);
    }

    /// <summary>
    /// Releases the window when its bound interface is disposed.
    /// </summary>
    public void RemoveOwnerAccent(Control window)
    {
        UpdateOwnerTitle(window, false);
        _ownerTitles.Remove(window);
        if (!_ownerWindows.Remove(window, out var entry))
            return;

        if (entry.Applied != null && ReferenceEquals(window.Stylesheet, entry.Applied))
            window.Stylesheet = entry.Original;
    }

    private void UpdateOwnerAccent(Control window)
    {
        UpdateOwnerTitle(window, _cfg.GetCVar(SWVars.UITerminal) && !UsesVanillaHud);
        var entry = _ownerWindows[window];
        var current = window.Stylesheet;
        if (entry.Applied != null && !ReferenceEquals(current, entry.Applied))
        {
            // Another owner changed the stylesheet; do not overwrite it.
            UpdateOwnerTitle(window, false);
            _ownerTitles.Remove(window);
            _ownerWindows.Remove(window);
            return;
        }

        if (!_cfg.GetCVar(SWVars.UITerminal) || UsesVanillaHud)
        {
            if (entry.Applied != null)
                window.Stylesheet = entry.Original;
            _ownerWindows[window] = (entry.Accent, window.Stylesheet, null);
            return;
        }

        // Preserve changes made while the accent was disabled.
        var original = entry.Applied == null ? current : entry.Original;
        var sheet = GetTerminal(entry.Accent);
        window.Stylesheet = sheet;
        _ownerWindows[window] = (entry.Accent, original, sheet);
    }

    /// <summary>
    /// The name players know a faction by, or null if the ID is not a faction.
    /// </summary>
    public string? GetFactionName(string? faction)
    {
        if (faction == null
            || !_proto.TryIndex<EntityPrototype>(faction, out var proto)
            || !proto.TryGetComponent<SWFactionComponent>(out var comp, _factory))
        {
            return null;
        }

        return comp.Name;
    }

    /// <summary>
    /// Remembers the local player's accent. It only shows with <c>sw.ui_player_accent</c> on.
    /// </summary>
    public void SetPlayerAccent(string accent)
    {
        _playerAccent = accent;
        Apply();
    }

    private void OnStateChanged(StateChangedEventArgs args)
    {
        // Menus and the lobby have no faction.
        if (args.NewState is LobbyState)
            _playerAccent = SWTerminalStyle.NeutralAccent;

        Apply();
    }

    private void Apply()
    {
        if (_sheets.SheetNanotrasen == null)
            return;

        var wanted = !UsesVanillaHud && _cfg.GetCVar(SWVars.UITerminal)
            ? GetTerminal(_cfg.GetCVar(SWVars.UIPlayerAccent) ? _playerAccent : SWTerminalStyle.NeutralAccent)
            : _plain ??= Build(Array.Empty<StyleRule>());

        if (!ReferenceEquals(UIManager.Stylesheet, wanted))
            UIManager.Stylesheet = wanted;

        ApplyTheme();
        foreach (var window in _ownerWindows.Keys.ToArray())
            UpdateOwnerAccent(window);
        ApplyHandAccent();
    }

    /// <summary>
    /// Colours the outline of the active hand and its status panel with the local player's faction.
    /// </summary>
    public void ApplyHandAccent()
    {
        if (UIManager.ActiveScreen?.GetWidget<HotbarGui>() is not { } hotbar)
            return;

        // Only our theme's outline is white. A tint would spoil the colours of any other theme.
        var color = !UsesVanillaHud && UIManager.CurrentTheme.ID == TerminalTheme
            ? SWTerminalStyle.AccentColor(_playerAccent)
            : Color.White;
        TintHandOutlines(hotbar, color);
    }

    private static void TintHandOutlines(Control control, Color color)
    {
        if (control is HandButton hand)
            hand.HighlightRect.Modulate = color;
        else if (control.Name == HandPanelOutline)
            control.Modulate = color;

        foreach (var child in control.Children)
        {
            TintHandOutlines(child, color);
        }
    }

    /// <summary>
    /// The terminal HUD is the default, not a rule: a player who picked a theme in the options keeps it.
    /// </summary>
    private void ApplyTheme()
    {
        if (UsesVanillaHud)
        {
            _vanillaApplied = true;
            UIManager.SetActiveTheme(_cfg.GetCVar(SWVars.HudStyle) == SWVars.MinimalistHudStyle
                ? MinimalistTheme
                : UIManager.DefaultTheme.ID);
            return;
        }

        var chosen = _cfg.GetCVar(CVars.InterfaceTheme);
        if (_vanillaApplied || chosen.Length == 0)
        {
            _vanillaApplied = false;
            UIManager.SetActiveTheme(chosen.Length > 0 ? chosen :
                _cfg.GetCVar(SWVars.UITerminal) ? TerminalTheme : UIManager.DefaultTheme.ID);
        }
    }

    private Stylesheet GetTerminal(string accent)
    {
        if (_terminal.TryGetValue(accent, out var sheet))
            return sheet;

        var global = SWTerminalGlobalRules.GetRules(_res).Concat(SWTerminalGlobalRules.GetAccentRules(accent));
        sheet = Build(global);
        _terminal[accent] = sheet;
        return sheet;
    }

    /// <summary>
    /// Our own windows use classes the base sheet lacks, so they keep their rules with the look turned off.
    /// They tie with the global rules, so they go last.
    /// </summary>
    private Stylesheet Build(IEnumerable<StyleRule> rules)
    {
        return new Stylesheet(_sheets.SheetNanotrasen.Rules.Concat(rules).Concat(SWTerminalStyle.GetRules(_res)).ToArray());
    }
}

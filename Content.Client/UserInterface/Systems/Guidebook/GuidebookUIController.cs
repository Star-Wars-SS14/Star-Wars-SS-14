using System.Linq;
using Content.Client.Gameplay;
using Content.Client.Guidebook;
using Content.Client.Guidebook.Controls;
using Content.Client.Lobby;
using Content.Client.Players.PlayTimeTracking;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Info;
using Content.Shared.CCVar;
using Content.Shared.Guidebook;
using Content.Shared.Input;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Configuration;
using static Robust.Client.UserInterface.Controls.BaseButton;
using Robust.Shared.Input.Binding;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.UserInterface.Systems.Guidebook;

public sealed partial class GuidebookUIController : UIController, IOnStateEntered<LobbyState>, IOnStateEntered<GameplayState>, IOnStateExited<LobbyState>, IOnStateExited<GameplayState>, IOnSystemChanged<GuidebookSystem>
{
    [UISystemDependency] private readonly GuidebookSystem _guidebookSystem = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private IConfigurationManager _configuration = default!;
    [Dependency] private JobRequirementsManager _jobRequirements = default!;

    private const int PlaytimeOpenGuidebook = 60;

    // SW start: remember whether the last opening used the general book.
    private bool _lastWasGeneral;
    private bool _openedGeneral;
    private string? _lastRulesId;
    // SW end
    private GuidebookWindow? _guideWindow;
    private MenuButton? GuidebookButton => UIManager.GetActiveUIWidgetOrNull<MenuBar.Widgets.GameTopMenuBar>()?.GuidebookButton;

    public void OnStateEntered(LobbyState state)
    {
        HandleStateEntered(state);
    }

    public void OnStateEntered(GameplayState state)
    {
        HandleStateEntered(state);
    }

    private void HandleStateEntered(State state)
    {
        DebugTools.Assert(_guideWindow == null);

        // setup window
        _guideWindow = UIManager.CreateWindow<GuidebookWindow>();
        _guideWindow.OnClose += OnWindowClosed;
        _guideWindow.OnOpen += OnWindowOpen;

        // SW start: the tutorial owns the automatic first-visit offer. Manual guidebook opening remains unchanged.
        if (state is LobbyState &&
            !_prototypeManager.EnumeratePrototypes<Content.Shared._SW.Tutorial.SWTutorialScenarioPrototype>().Any() &&
            _jobRequirements.FetchOverallPlaytime() < TimeSpan.FromMinutes(PlaytimeOpenGuidebook))
        {
            OpenGuidebook();
            _guideWindow.RecenterWindow(new(0.5f, 0.5f));
            _guideWindow.SetPositionFirst();
        }

        // SW end

        // setup keybinding
        CommandBinds.Builder
            .Bind(ContentKeyFunctions.OpenGuidebook,
                InputCmdHandler.FromDelegate(_ => ToggleGuidebook()))
            .Register<GuidebookUIController>();
    }

    public void OnStateExited(LobbyState state)
    {
        HandleStateExited();
    }

    public void OnStateExited(GameplayState state)
    {
        HandleStateExited();
    }

    private void HandleStateExited()
    {
        if (_guideWindow == null)
            return;

        _guideWindow.OnClose -= OnWindowClosed;
        _guideWindow.OnOpen -= OnWindowOpen;

        // shutdown
        _guideWindow.Dispose();
        _guideWindow = null;
        // SW start
        _lastWasGeneral = false;
        _openedGeneral = false;
        _lastRulesId = null;
        // SW end
        CommandBinds.Unregister<GuidebookUIController>();
    }

    public void OnSystemLoaded(GuidebookSystem system)
    {
        _guidebookSystem.OnGuidebookOpen += OpenGuidebook;
    }

    public void OnSystemUnloaded(GuidebookSystem system)
    {
        _guidebookSystem.OnGuidebookOpen -= OpenGuidebook;
    }

    internal void UnloadButton()
    {
        if (GuidebookButton == null)
            return;

        GuidebookButton.OnPressed -= GuidebookButtonOnPressed;
    }

    internal void LoadButton()
    {
        if (GuidebookButton == null)
            return;

        GuidebookButton.OnPressed += GuidebookButtonOnPressed;
    }

    private void GuidebookButtonOnPressed(ButtonEventArgs obj)
    {
        ToggleGuidebook();
    }

    public void ToggleGuidebook()
    {
        if (_guideWindow == null)
            return;

        if (_guideWindow.IsOpen)
        {
            UIManager.ClickSound();
            _guideWindow.Close();
        }
        else
        {
            OpenGuidebook();
        }
    }

    private void OnWindowClosed()
    {
        if (GuidebookButton != null)
            GuidebookButton.Pressed = false;
    }

    private void OnWindowOpen()
    {
        if (GuidebookButton != null)
            GuidebookButton.Pressed = true;
    }

    /// <summary>
    ///     Opens or closes the guidebook.
    /// </summary>
    /// <param name="guides">What guides should be shown. If not specified, this will instead list all the entries</param>
    /// <param name="rootEntries">A list of guides that should form the base of the table of contents. If not specified,
    /// this will automatically simply be a list of all guides that have no parent.</param>
    /// <param name="forceRoot">This forces a singular guide to contain all other guides. This guide will
    /// contain its own children, in addition to what would normally be the root guides if this were not
    /// specified.</param>
    /// <param name="includeChildren">Whether or not to automatically include child entries. If false, this will ONLY
    /// show the specified entries</param>
    /// <param name="selected">The guide whose contents should be displayed when the guidebook is opened</param>
    public void OpenGuidebook(
        Dictionary<ProtoId<GuideEntryPrototype>, GuideEntry>? guides = null,
        List<ProtoId<GuideEntryPrototype>>? rootEntries = null,
        ProtoId<GuideEntryPrototype>? forceRoot = null,
        bool includeChildren = true,
        ProtoId<GuideEntryPrototype>? selected = null)
    {
        if (_guideWindow == null)
            return;

        if (GuidebookButton != null)
            GuidebookButton.SetClickPressed(!_guideWindow.IsOpen);

        // SW start: the general book contains the active rules and project guides.
        GuideEntryPrototype? coreRules = null;
        // SW end
        if (guides == null)
        {
            // SW start: keep link targets available without adding them as menu roots.
            coreRules = UIManager.GetUIController<InfoUIController>().GetCoreRuleEntry();
            guides = _prototypeManager.EnumeratePrototypes<GuideEntryPrototype>()
                .Where(x => x.RuleEntry || IsSWGuide(x) ||
                    x.Text.CanonPath.StartsWith("/ServerInfo/Guidebook/ServerRules/", System.StringComparison.Ordinal))
                .ToDictionary(x => new ProtoId<GuideEntryPrototype>(x.ID), x => (GuideEntry)x);
            guides[coreRules.Id] = coreRules;
            if (rootEntries == null)
            {
                var roots = guides.Values.Where(IsSWGuide)
                    .Select(x => new ProtoId<GuideEntryPrototype>(x.Id)).ToHashSet();
                foreach (var guide in guides.Values.Where(IsSWGuide))
                    roots.ExceptWith(guide.Children);
                roots.Add(coreRules.Id);
                rootEntries = roots.ToList();
            }
            // UpdateGuides compares entries only, so force a rebuild when the roots change.
            if (_lastWasGeneral && _lastRulesId != coreRules.Id)
                _guideWindow.UpdateGuides(new());
            // SW end
        }
        else if (includeChildren)
        {
            var oldGuides = guides;
            guides = new(oldGuides);
            foreach (var guide in oldGuides.Values)
            {
                RecursivelyAddChildren(guide, guides);
            }
        }

        if (selected == null)
        {
            if ((coreRules == null || (_lastWasGeneral && _lastRulesId == coreRules.Id)) &&
                _guideWindow.Selected is { } lastEntry && guides.ContainsKey(lastEntry))
            {
                selected = lastEntry;
            }
            else
            {
                var defaultGuide = _configuration.GetCVar(CCVars.DefaultGuide);
                selected = coreRules == null || (!_openedGeneral && IsVisibleGuide(defaultGuide, guides, rootEntries!, coreRules))
                    ? defaultGuide
                    : coreRules.Id;
            }
        }
        // SW start: fall back to active rules for unavailable general selections.
        if (coreRules != null && (selected == null || !guides.ContainsKey(selected.Value)))
            selected = coreRules.Id;
        _lastWasGeneral = coreRules != null;
        if (_lastWasGeneral)
            _openedGeneral = true;
        _lastRulesId = coreRules?.Id;
        // SW end
        var changed = _guideWindow.UpdateGuides(guides, rootEntries, forceRoot, selected);

        // Expand up to depth-2.
        if (changed)
        {
            _guideWindow.Tree.SetAllExpanded(false);
            _guideWindow.Tree.SetAllExpanded(true, 1);
        }

        _guideWindow.OpenCenteredRight();
    }

    // SW start: match the tree's rule-entry filtering when choosing a default page.
    private static bool IsVisibleGuide(ProtoId<GuideEntryPrototype> target,
        Dictionary<ProtoId<GuideEntryPrototype>, GuideEntry> guides,
        List<ProtoId<GuideEntryPrototype>> roots,
        GuideEntryPrototype coreRules)
    {
        var pending = new Stack<ProtoId<GuideEntryPrototype>>(roots);
        var visited = new HashSet<ProtoId<GuideEntryPrototype>>();
        while (pending.TryPop(out var id))
        {
            if (!visited.Add(id) || !guides.TryGetValue(id, out var entry) ||
                (entry.RuleEntry && entry.Id != coreRules.Id))
                continue;
            if (id == target)
                return true;
            foreach (var child in entry.Children)
                pending.Push(child);
        }
        return false;
    }
    // SW end

    // SW start: project guide resources share this directory.
    private static bool IsSWGuide(GuideEntry entry) =>
        entry.Text.CanonPath.StartsWith("/ServerInfo/_SW/Guidebook/", System.StringComparison.Ordinal);
    // SW end

    public void OpenGuidebook(
        List<ProtoId<GuideEntryPrototype>> guideList,
        List<ProtoId<GuideEntryPrototype>>? rootEntries = null,
        ProtoId<GuideEntryPrototype>? forceRoot = null,
        bool includeChildren = true,
        ProtoId<GuideEntryPrototype>? selected = null)
    {
        Dictionary<ProtoId<GuideEntryPrototype>, GuideEntry> guides = new();
        foreach (var guideId in guideList)
        {
            if (!_prototypeManager.TryIndex(guideId, out var guide))
            {
                Log.Error($"Encountered unknown guide prototype: {guideId}");
                continue;
            }
            guides.Add(guideId, guide);
        }

        OpenGuidebook(guides, rootEntries, forceRoot, includeChildren, selected);
    }

    public void CloseGuidebook()
    {
        if (_guideWindow == null)
            return;

        if (_guideWindow.IsOpen)
        {
            UIManager.ClickSound();
            _guideWindow.Close();
        }
    }

    private void RecursivelyAddChildren(GuideEntry guide, Dictionary<ProtoId<GuideEntryPrototype>, GuideEntry> guides)
    {
        foreach (var childId in guide.Children)
        {
            if (guides.ContainsKey(childId))
                continue;

            if (!_prototypeManager.TryIndex(childId, out var child))
            {
                Log.Error($"Encountered unknown guide prototype: {childId} as a child of {guide.Id}. If the child is not a prototype, it must be directly provided.");
                continue;
            }

            guides.Add(childId, child);
            RecursivelyAddChildren(child, guides);
        }
    }
}

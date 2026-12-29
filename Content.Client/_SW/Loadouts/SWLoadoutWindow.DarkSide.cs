using Content.Client._SW.UserInterface;
using Content.Shared._SW.DarkSide;
using Content.Shared.Preferences.Loadouts;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.Client._SW.Loadouts;

public sealed partial class SWLoadoutWindow
{
    private bool IsCorruptionTab()
    {
        return _activeTab is { Count: 1 } && _activeTab[0].ID == SWDarkSideCorruption.Group.Id;
    }

    private void BuildCorruptionControls(LoadoutGroupPrototype group)
    {
        if (group.Loadouts.Count == 0)
            return;

        var level = 0;
        if (_loadout.SelectedLoadouts.TryGetValue(group.ID, out var selected) && selected.Count > 0)
        {
            var index = group.Loadouts.IndexOf(selected[0].Prototype);
            if (index >= 0)
                level = index;
        }

        var heading = new Label { StyleClasses = { SWTerminalStyle.Heading } };
        var name = new Label { StyleClasses = { SWTerminalStyle.Value } };
        var description = new RichTextLabel { StyleClasses = { SWTerminalStyle.Text } };
        var slider = new Slider
        {
            MinValue = 0,
            MaxValue = group.Loadouts.Count - 1,
            Rounded = true,
            Value = level,
            HorizontalExpand = true,
            Margin = new Thickness(0, 10, 0, 10),
        };

        void UpdateLabels(int value)
        {
            heading.Text = Loc.GetString("sw-dark-side-ui-level", ("level", value), ("max", group.Loadouts.Count - 1));
            if (_proto.TryIndex(group.Loadouts[value], out var item))
            {
                heading.FontColorOverride = item.SWDarkSide?.EyeColor ?? SWTerminalStyle.AccentColor(Accent);
                name.Text = Loc.GetString(item.Name);
            }
            else
            {
                heading.FontColorOverride = SWTerminalStyle.AccentColor(Accent);
                name.Text = string.Empty;
            }
            description.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString($"sw-dark-side-ui-description-{value}")));
        }

        UpdateLabels(level);
        slider.OnValueChanged += range =>
        {
            var value = (int) range.Value;
            if (!_proto.TryIndex(group.Loadouts[value], out var item))
                return;

            _loadout.SelectedLoadouts[group.ID] = new List<Loadout> { new() { Prototype = item.ID } };
            _notApplied.Remove(group.ID);
            _beforeReset = null;
            UpdateLabels(value);
            Changed(rebuildRows: false);
        };

        Rows.AddChild(heading);
        Rows.AddChild(slider);
        Rows.AddChild(name);
        Rows.AddChild(description);
    }
}

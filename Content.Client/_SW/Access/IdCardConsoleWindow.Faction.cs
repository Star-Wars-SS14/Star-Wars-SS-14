using Content.Shared._SW.Access;
using Content.Shared.Access;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;
using static Content.Shared.Access.Components.IdCardConsoleComponent;

namespace Content.Client.Access.UI;

public sealed partial class IdCardConsoleWindow
{
    private bool _faction;
    private bool _factionEnabled;
    private NetEntity? _privilegedId;
    private NetEntity? _targetId;

    private HashSet<ProtoId<JobPrototype>>? InitializeFaction(SWFactionIdConsoleComponent? faction)
    {
        _faction = faction != null;
        if (faction == null)
            return null;
        CrewManifestButton.Visible = false;
        _accessButtons.Columns = 2;
        JobPresetOptionButton.AddItem("—", -1);
        SelectAllButton.Disabled = true;
        DeselectAllButton.Disabled = true;
        return faction.GetJobs(_prototypeManager);
    }

    private void UpdateFactionState(IdCardConsoleBoundUserInterfaceState state, bool enabled)
    {
        if (!_faction)
            return;
        if (_privilegedId != state.SWPrivilegedId || _targetId != state.SWTargetId)
        {
            _lastFullName = null;
            _lastJobTitle = null;
            _lastJobProto = null;
        }
        _privilegedId = state.SWPrivilegedId;
        _targetId = state.SWTargetId;
        _factionEnabled = enabled;
        SelectAllButton.Disabled = !enabled;
        DeselectAllButton.Disabled = !enabled;
    }

    private void SendConsoleData(string name, string title, List<ProtoId<AccessLevelPrototype>> access,
        ProtoId<JobPrototype>? job)
    {
        if (_faction)
            _owner.SubmitFactionData(name, title, access, job, _privilegedId, _targetId);
        else
            _owner.SubmitData(name, title, access, job);
    }
}

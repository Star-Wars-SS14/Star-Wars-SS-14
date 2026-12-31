using System.Linq;
using Content.Server.Access.Components;
using Content.Server.Access.Systems;
using Content.Server.Chat.Systems;
using Content.Server.Containers;
using Content.Shared._SW.Access;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Administration.Logs;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.Construction;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage.Systems;
using Content.Shared.Database;
using Content.Shared.Roles;
using Content.Shared.StationRecords;
using Content.Shared.StationRecords.Components;
using Content.Shared.StationRecords.Systems;
using Content.Shared.Throwing;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._SW.Access;

public sealed partial class SWFactionIdConsoleSystem : EntitySystem
{
    [Dependency] private ItemSlotsSystem _slots = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private StationRecordsSystem _records = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private AccessReaderSystem _reader = default!;
    [Dependency] private AccessSystem _access = default!;
    [Dependency] private IdCardSystem _cards = default!;
    [Dependency] private ISharedAdminLogManager _log = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ChatSystem _chat = default!;

    public override void Initialize()
    {
        base.Initialize();
        Subs.BuiEvents<SWFactionIdConsoleComponent>(SWFactionIdConsoleUiKey.Key, subs =>
        {
            subs.Event<SWFactionIdConsoleWriteMessage>(OnWrite);
        });
        SubscribeLocalEvent<SWFactionIdConsoleComponent, ComponentStartup>(UpdateUi);
        SubscribeLocalEvent<SWFactionIdConsoleComponent, EntInsertedIntoContainerMessage>(UpdateUi);
        SubscribeLocalEvent<SWFactionIdConsoleComponent, EntRemovedFromContainerMessage>(UpdateUi);
        SubscribeLocalEvent<SWFactionIdConsoleComponent, DamageChangedEvent>(OnDamage);
        SubscribeLocalEvent<SWFactionIdConsoleComponent, MachineDeconstructedEvent>(OnDeconstruct,
            before: [typeof(EmptyOnMachineDeconstructSystem), typeof(ItemSlotsSystem)]);
    }

    private bool Permissions(EntityUid uid, SWFactionIdConsoleComponent console, out HashSet<ProtoId<AccessLevelPrototype>> permissions)
    {
        permissions = new();
        if (_slots.GetItemOrNull(uid, SWFactionIdConsoleComponent.PrivilegedIdCardSlotId) is not { Valid: true } card ||
            !TryComp<PresetIdCardComponent>(card, out var preset) || preset.JobName is not { } job ||
            !TryComp<AccessComponent>(card, out var access) || !access.Enabled ||
            (TryComp<AccessReaderComponent>(uid, out var reader) && !_reader.IsAllowed(card, uid, reader)))
            return false;
        if (job == console.LeaderJob)
            permissions.UnionWith(console.AccessLevels);
        else if (console.DepartmentHeads.Contains(job))
            permissions.UnionWith(access.Tags.Intersect(console.AccessLevels));
        else
            return false;
        return true;
    }

    private void UpdateUi(EntityUid uid, SWFactionIdConsoleComponent console, EntityEventArgs args)
    {
        if (!console.Initialized)
            return;
        var state = new SWFactionIdConsoleState();
        if (_slots.GetItemOrNull(uid, SWFactionIdConsoleComponent.PrivilegedIdCardSlotId) is { Valid: true } privileged)
        {
            state.PrivilegedId = GetNetEntity(privileged);
            state.PrivilegedName = Name(privileged);
        }
        state.Authorized = Permissions(uid, console, out var permissions);
        if (state.Authorized)
            state.Allowed = permissions.ToList();
        if (_slots.GetItemOrNull(uid, SWFactionIdConsoleComponent.TargetIdCardSlotId) is { Valid: true } target &&
            TryComp<IdCardComponent>(target, out var card) && TryComp<AccessComponent>(target, out var access))
        {
            state.TargetId = GetNetEntity(target);
            state.TargetName = Name(target);
            state.FullName = card.FullName;
            state.JobTitle = card.LocalizedJobTitle;
            state.Access = access.Tags.Intersect(console.AccessLevels).ToList();
            state.JobPrototype = card.JobPrototype ?? new ProtoId<JobPrototype>(string.Empty);
            if (TryComp<StationRecordKeyStorageComponent>(target, out var storage) && storage.Key is { } key &&
                _records.TryGetRecord<GeneralStationRecord>(key, out var record))
                state.JobPrototype = record.JobPrototype;
        }
        _ui.SetUiState(uid, SWFactionIdConsoleUiKey.Key, state);
    }

    private void OnWrite(Entity<SWFactionIdConsoleComponent> ent, ref SWFactionIdConsoleWriteMessage msg)
    {
        var (uid, console) = ent;
        if (msg.Actor is not { Valid: true } actor ||
            !TryComp<ActivatableUIComponent>(uid, out var activatable) || activatable.CurrentSingleUser != actor ||
            !_ui.IsUiOpen(uid, SWFactionIdConsoleUiKey.Key, actor) || HasInvalidPayload(msg) ||
            _slots.GetItemOrNull(uid, SWFactionIdConsoleComponent.PrivilegedIdCardSlotId) is not { Valid: true } privileged ||
            _slots.GetItemOrNull(uid, SWFactionIdConsoleComponent.TargetIdCardSlotId) is not { Valid: true } target ||
            msg.PrivilegedId != GetNetEntity(privileged) || msg.TargetId != GetNetEntity(target) ||
            !TryComp<IdCardComponent>(target, out var card) || !TryComp<AccessComponent>(target, out var targetAccess) ||
            !Permissions(uid, console, out var permissions))
        {
            UpdateUi(uid, console, msg);
            return;
        }
        JobPrototype? job = null;
        if ((msg.JobPrototype is { } jobId && (!console.GetJobs(ProtoMan).Contains(jobId) || !ProtoMan.TryIndex(jobId, out job))) ||
            msg.AccessList.Any(tag => !console.AccessLevels.Contains(tag)))
        {
            UpdateUi(uid, console, msg);
            return;
        }
        var old = targetAccess.Tags.ToHashSet();
        var current = old.Intersect(console.AccessLevels).ToHashSet();
        var requested = msg.AccessList.ToHashSet();
        if (!current.Except(requested).Concat(requested.Except(current)).All(permissions.Contains))
        {
            UpdateUi(uid, console, msg);
            return;
        }

        _cards.TryChangeFullName(target, msg.FullName, player: actor);
        _cards.TryChangeJobTitle(target, msg.JobTitle, player: actor);
        if (job != null && ProtoMan.Resolve(job.Icon, out var icon))
        {
            _cards.TryChangeJobIcon(target, icon, player: actor);
            _cards.TryChangeJobDepartment(target, job);
        }
        if (TryComp<StationRecordKeyStorageComponent>(target, out var storage) && storage.Key is { } key &&
            _records.TryGetRecord<GeneralStationRecord>(key, out var record))
        {
            record.Name = card.FullName ?? string.Empty;
            record.JobTitle = card.LocalizedJobTitle ?? string.Empty;
            if (job != null)
            {
                record.JobPrototype = job.ID;
                record.JobIcon = job.Icon;
            }
            _records.Synchronize(key);
        }
        else if (job != null)
            card.JobPrototype = job.ID;

        var final = requested.Union(old.Except(console.AccessLevels)).ToList();
        if (!old.SetEquals(final))
        {
            _access.TrySetTags(target, final);
            var changes = requested.Except(current).Select(tag => "+" + tag)
                .Concat(current.Except(requested).Select(tag => "-" + tag));
            _log.Add(LogType.Action, $"{actor} has modified {target} with the following accesses: [{string.Join(", ", changes)}] [{string.Join(", ", final)}]");
        }
        UpdateUi(uid, console, msg);
    }

    private bool HasInvalidPayload(SWFactionIdConsoleWriteMessage msg) =>
        msg.FullName == null || msg.JobTitle == null || msg.AccessList == null ||
        msg.FullName.Length > _config.GetCVar(CCVars.MaxNameLength) ||
        msg.JobTitle.Length > _config.GetCVar(CCVars.MaxIdJobLength);

    private void OnDeconstruct(Entity<SWFactionIdConsoleComponent> ent, ref MachineDeconstructedEvent args) => Drop(ent);

    private void OnDamage(Entity<SWFactionIdConsoleComponent> ent, ref DamageChangedEvent args)
    {
        if (Drop(ent))
            _chat.TrySendInGameICMessage(ent, Loc.GetString("id-card-console-damaged"), InGameICChatType.Speak, true);
    }

    private bool Drop(Entity<SWFactionIdConsoleComponent> ent)
    {
        if (!TryComp<ItemSlotsComponent>(ent, out var slots))
            return false;
        var dropped = false;
        foreach (var slot in slots.Slots.Values)
        {
            if (slot.Item is not { } item || slot.ContainerSlot == null || !_containers.Remove(item, slot.ContainerSlot))
                continue;
            _throwing.TryThrow(item, _random.NextVector2(), baseThrowSpeed: 5f);
            dropped = true;
        }
        return dropped;
    }
}

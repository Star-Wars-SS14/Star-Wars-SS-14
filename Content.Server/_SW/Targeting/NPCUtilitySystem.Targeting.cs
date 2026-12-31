using Content.Server.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.PDA;
using Content.Shared.StationRecords;
using Content.Shared.StationRecords.Components;
using Content.Shared.StationRecords.Systems;

namespace Content.Server.NPC.Systems;

public sealed partial class NPCUtilitySystem
{
    [Dependency] private SharedIdCardSystem _idCards = default!;
    [Dependency] private StationRecordsSystem _records = default!;

    private bool TryGetTargetJob(EntityUid targetUid, out string job)
    {
        job = string.Empty;

        if (_inventory.TryGetSlotEntity(targetUid, "id", out var idSlot))
        {
            var cardUid = idSlot.Value;
            if (_idCards.TryGetIdCard(cardUid, out var idCard))
            {
                cardUid = idCard.Owner;
                if (TryComp<StationRecordKeyStorageComponent>(cardUid, out var storage) &&
                    storage.Key is { } key &&
                    _records.TryGetRecord<GeneralStationRecord>(key, out var record) &&
                    !string.IsNullOrEmpty(record.JobPrototype))
                {
                    job = record.JobPrototype;
                    return true;
                }

                if (idCard.Comp.JobPrototype is { } cardJob && !string.IsNullOrEmpty(cardJob.Id))
                {
                    job = cardJob.Id;
                    return true;
                }
            }

            if (!HasComp<PdaComponent>(cardUid) && TryComp<PresetIdCardComponent>(cardUid, out var preset) &&
                preset.JobName is { } presetJob && !string.IsNullOrEmpty(presetJob.Id))
            {
                job = presetJob.Id;
                return true;
            }
        }

        if (TryComp<PresetIdCardComponent>(targetUid, out var targetIdComp) &&
            targetIdComp.JobName is { } targetJob && !string.IsNullOrEmpty(targetJob.Id))
        {
            job = targetJob.Id;
            return true;
        }

        return false;
    }
}

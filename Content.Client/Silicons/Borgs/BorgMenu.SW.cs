using Content.Shared._SW.Droids;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Systems;

namespace Content.Client.Silicons.Borgs;

public sealed partial class BorgMenu
{
    private bool _swRemovalLocked;

    private bool SWRemovalLocked() =>
        _entity.HasComponent<SWDroidPlayerInteractionComponent>(Entity) &&
        _entity.TryGetComponent<MindContainerComponent>(Entity, out var mind) && mind.HasMind &&
        _entity.System<MobStateSystem>().IsAlive(Entity);

    private bool SWModuleRemovalLocked(EntityUid module, bool locked) =>
        locked && (_entity.HasComponent<SWDroidPersonalityModuleComponent>(module) ||
                   _entity.HasComponent<SWDroidFactionModuleComponent>(module));
}

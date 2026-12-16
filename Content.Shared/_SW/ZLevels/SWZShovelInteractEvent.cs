using Content.Shared.Interaction;

namespace Content.Shared._SW.ZLevels;

/// <summary>Shovel interaction not consumed by the ordinary plant tray handler.</summary>
[ByRefEvent]
public readonly record struct SWZShovelInteractEvent(AfterInteractEvent Interaction);

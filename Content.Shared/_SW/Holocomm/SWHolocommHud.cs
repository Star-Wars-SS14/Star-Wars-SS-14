using Robust.Shared.Serialization;

namespace Content.Shared._SW.Holocomm;

[Serializable, NetSerializable]
public sealed class SWHolocommHudState(NetEntity body, int number, SWHolocommPreset[] presets) : EntityEventArgs
{
    public readonly NetEntity Body = body;
    public readonly int Number = number;
    public readonly SWHolocommPreset[] Presets = presets;
}

[Serializable, NetSerializable]
public sealed class SWHolocommHudRefresh : EntityEventArgs;

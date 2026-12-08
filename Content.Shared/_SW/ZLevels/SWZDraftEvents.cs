using Robust.Shared.Serialization;

namespace Content.Shared._SW.ZLevels;

[Serializable, NetSerializable]
public enum SWZDraftAction : byte
{
    AddBelow,
    Save,
    OpenLatest,
    AddAbove,
}

[Serializable, NetSerializable]
public sealed class SWZDraftRequest(NetEntity currentMap, SWZDraftAction action, string path = "") : EntityEventArgs
{
    public readonly NetEntity CurrentMap = currentMap;
    public readonly SWZDraftAction Action = action;
    public readonly string Path = path;
}

[Serializable, NetSerializable]
public sealed class SWZDraftResult(string message) : EntityEventArgs
{
    public readonly string Message = message;
}

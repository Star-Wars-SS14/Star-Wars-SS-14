using Robust.Shared.Serialization;

namespace Content.Shared._SW.Species;

public static class SWSithPurebloodAccess
{
    public const string Species = "SithPureblood";
}

[Serializable, NetSerializable]
public sealed class SWSithPurebloodAccessEvent(bool allowed) : EntityEventArgs
{
    public bool Allowed = allowed;
}

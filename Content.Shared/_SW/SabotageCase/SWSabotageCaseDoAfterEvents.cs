using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._SW.SabotageCase;

[Serializable, NetSerializable]
public sealed partial class SWSabotageCaseInstallDoAfterEvent : DoAfterEvent
{
    public int Generation;

    public override DoAfterEvent Clone() => new SWSabotageCaseInstallDoAfterEvent { Generation = Generation };
}

[Serializable, NetSerializable]
public sealed partial class SWSabotageCaseDisarmDoAfterEvent : SimpleDoAfterEvent;

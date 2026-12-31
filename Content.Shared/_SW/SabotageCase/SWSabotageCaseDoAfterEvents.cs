using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._SW.SabotageCase;

[Serializable, NetSerializable]
public sealed partial class SWSabotageCaseInstallDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class SWSabotageCaseDisarmDoAfterEvent : SimpleDoAfterEvent;

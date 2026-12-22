using Robust.Shared.Serialization;

namespace Content.Shared._SW.PDA;

[Serializable, NetSerializable]
public sealed class SWPdaToggleFlashlightMessage : BoundUserInterfaceMessage { }

[Serializable, NetSerializable]
public sealed class SWPdaEjectBankCardMessage : BoundUserInterfaceMessage { }

[Serializable, NetSerializable]
public sealed class SWPdaEjectIdCardMessage : BoundUserInterfaceMessage { }

[Serializable, NetSerializable]
public sealed class SWPdaUiBeepMessage : BoundUserInterfaceMessage { }

[Serializable, NetSerializable]
public sealed class SWPdaTakeQuestMessage : BoundUserInterfaceMessage
{
    public int QuestId;
}

[Serializable, NetSerializable]
public sealed class SWPdaLeaveQuestMessage : BoundUserInterfaceMessage
{
    public int QuestId;
}

[Serializable, NetSerializable]
public sealed class SWPdaCompleteQuestMessage : BoundUserInterfaceMessage
{
    public int QuestId;
}

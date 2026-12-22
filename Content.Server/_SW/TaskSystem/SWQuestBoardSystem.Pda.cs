using Content.Shared._SW.QuestBoard;

namespace Content.Server._SW.QuestBoard;

// PDA terminal reuses the board's own handlers instead of duplicating quest logic.
public sealed partial class SWQuestBoardSystem
{
    private Entity<SWQuestBoardComponent>? FindQuestBoard()
    {
        var query = EntityQueryEnumerator<SWQuestBoardComponent>();
        while (query.MoveNext(out var uid, out var component))
            return new Entity<SWQuestBoardComponent>(uid, component);

        return null;
    }

    public void TakeQuestFromTerminal(EntityUid actor, int questId)
    {
        if (FindQuestBoard() is not { } board)
            return;

        var message = new SWQuestTakeMessage { Id = questId, Actor = actor };
        OnTake(board, ref message);
    }

    public void LeaveQuestFromTerminal(EntityUid actor, int questId)
    {
        if (FindQuestBoard() is not { } board)
            return;

        var message = new SWQuestLeaveMessage { Id = questId, Actor = actor };
        OnLeave(board, ref message);
    }

    public void CompleteQuestFromTerminal(EntityUid actor, int questId)
    {
        if (FindQuestBoard() is not { } board)
            return;

        var message = new SWQuestCompleteMessage { Id = questId, Actor = actor };
        OnComplete(board, ref message);
    }
}

using System.Collections.Generic;
using Content.Shared._SW.QuestBoard;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;

namespace Content.Server._SW.QuestBoard;

// PDA terminal reuses the board's own handlers instead of duplicating quest logic.
public sealed partial class SWQuestBoardSystem
{
    /// <summary>
    /// Finds the nearest quest board the actor can reach without obstructions.
    /// Returns false when no board is within interaction range so terminal actions
    /// never run against an arbitrary distant board.
    /// </summary>
    public bool TryFindNearbyBoard(EntityUid actor, out Entity<SWQuestBoardComponent> board)
    {
        board = default;
        if (TerminatingOrDeleted(actor) || !TryComp<TransformComponent>(actor, out var actorTransform))
            return false;

        var actorPosition = _transform.GetWorldPosition(actorTransform);
        var bestDistance = float.MaxValue;
        var found = false;

        var boards = EntityQueryEnumerator<SWQuestBoardComponent>();
        while (boards.MoveNext(out var uid, out var component))
        {
            if (TerminatingOrDeleted(uid) || !TryComp<TransformComponent>(uid, out var boardTransform))
                continue;
            if (actorTransform.MapID != boardTransform.MapID)
                continue;
            if (!_interaction.InRangeUnobstructed(actor, uid, range: SharedInteractionSystem.InteractionRange))
                continue;

            var distance = (_transform.GetWorldPosition(boardTransform) - actorPosition).LengthSquared();
            if (distance >= bestDistance)
                continue;

            bestDistance = distance;
            board = new Entity<SWQuestBoardComponent>(uid, component);
            found = true;
        }

        return found;
    }

    public void TakeQuestFromTerminal(EntityUid actor, int questId)
    {
        if (!TryFindNearbyBoard(actor, out var board))
            return;

        var message = new SWQuestTakeMessage { Id = questId, Actor = actor };
        OnTake(board, ref message);
    }

    public void LeaveQuestFromTerminal(EntityUid actor, int questId)
    {
        if (!TryFindNearbyBoard(actor, out var board))
            return;

        var message = new SWQuestLeaveMessage { Id = questId, Actor = actor };
        OnLeave(board, ref message);
    }

    public void CompleteQuestFromTerminal(EntityUid actor, int questId)
    {
        if (!TryFindNearbyBoard(actor, out var board))
            return;

        var message = new SWQuestCompleteMessage { Id = questId, Actor = actor };
        OnComplete(board, ref message);
    }

    /// <summary>
    /// Copies the shared quest pool into a PDA state once. Every board exposes the same
    /// global pool, so iterating boards would duplicate each quest.
    /// </summary>
    public void AppendQuestsTo(List<SWQuestRecord> destination)
    {
        if (_quests.Count == 0)
            return;

        var boards = EntityQueryEnumerator<SWQuestBoardComponent>();
        if (!boards.MoveNext(out _, out _))
            return;

        destination.AddRange(_quests);
    }
}

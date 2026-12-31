using Content.Server._SW.SaberUnwelding;
using Content.Server.Construction.Components;
using Content.Shared.Construction;
using Content.Shared.Construction.Steps;
using Content.Shared.Interaction;

namespace Content.Server.Construction;

public sealed partial class ConstructionSystem
{
    // Only the configured welding step can be substituted; all actions remain owned by construction.
    public bool SWCanCutStep(EntityUid uid, SWSaberCutStep setting, out int edgeIndex)
    {
        edgeIndex = -1;
        if (!TryComp<ConstructionComponent>(uid, out var construction) ||
            construction.Graph != setting.Graph || construction.Node != setting.Node ||
            construction.StepIndex != setting.Step || construction.InteractionQueue.Count != 0 ||
            GetCurrentNode(uid, construction) is not { } node ||
            node.GetEdgeIndex(setting.Target) is not { } index ||
            (construction.EdgeIndex != null && construction.EdgeIndex != index))
            return false;

        var edge = node.Edges[index];
        if (GetStepFromEdge(edge, setting.Step) is not ToolConstructionGraphStep step ||
            step.Tool != "Welding" || !CheckConditions(uid, edge.Conditions))
            return false;

        edgeIndex = index;
        return true;
    }

    public bool SWFinishCutStep(EntityUid uid, SWSaberCutStep setting, int edgeIndex,
        InteractUsingEvent interaction, Content.Shared.DoAfter.DoAfter doAfter)
    {
        if (!SWCanCutStep(uid, setting, out var currentIndex) || currentIndex != edgeIndex ||
            !TryComp<ConstructionComponent>(uid, out var construction) ||
            GetCurrentNode(uid, construction) is not { } node)
            return false;

        var wasOnEdge = construction.EdgeIndex != null;
        var completed = new ConstructionInteractDoAfterEvent(EntityManager, interaction) { DoAfter = doAfter };
        var result = HandleEdge(uid, completed, node.Edges[edgeIndex], false, construction);
        if (result != HandleResult.True)
            return false;
        if (!wasOnEdge && !construction.Deleted && construction.Node == setting.Node)
            construction.EdgeIndex = edgeIndex;
        return true;
    }
}

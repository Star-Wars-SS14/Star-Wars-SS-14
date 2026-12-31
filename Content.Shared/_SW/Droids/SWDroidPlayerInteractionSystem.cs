using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Components;
using Content.Shared.Item;
using Content.Shared.Mind.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.UserInterface;
using Robust.Shared.GameStates;

namespace Content.Shared._SW.Droids;

/// <summary>Interaction restrictions and manipulator for a player-controlled droid.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class SWDroidPlayerInteractionComponent : Component
{
    public bool AddedPuller;
    public bool AddedComplexInteraction;
}

public sealed partial class SWDroidPlayerInteractionSystem : EntitySystem
{
    private const string Manipulator = "sw-droid-manipulator";
    [Dependency] private SharedHandsSystem _hands = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWDroidPlayerInteractionComponent, MindAddedMessage>(OnMindAdded);
        SubscribeLocalEvent<SWDroidPlayerInteractionComponent, MindRemovedMessage>(OnMindRemoved);
        SubscribeLocalEvent<SWDroidPlayerInteractionComponent, PickupAttemptEvent>(OnPickup);
        SubscribeLocalEvent<SWDroidPlayerInteractionComponent, UserOpenActivatableUIAttemptEvent>(OnOpenUi);
    }

    private void OnMindAdded(Entity<SWDroidPlayerInteractionComponent> ent, ref MindAddedMessage args)
    {
        if (TryComp<HandsComponent>(ent, out var hands))
            _hands.AddHand((ent.Owner, hands), Manipulator, HandLocation.Middle);

        if (!HasComp<PullerComponent>(ent))
        {
            EnsureComp<PullerComponent>(ent);
            ent.Comp.AddedPuller = true;
        }

        if (!HasComp<ComplexInteractionComponent>(ent))
        {
            EnsureComp<ComplexInteractionComponent>(ent);
            ent.Comp.AddedComplexInteraction = true;
        }
    }

    private void OnMindRemoved(Entity<SWDroidPlayerInteractionComponent> ent, ref MindRemovedMessage args)
    {
        if (TryComp<HandsComponent>(ent, out var hands))
            _hands.RemoveHand((ent.Owner, hands), Manipulator);

        if (ent.Comp.AddedPuller)
        {
            RemComp<PullerComponent>(ent);
            ent.Comp.AddedPuller = false;
        }

        if (ent.Comp.AddedComplexInteraction)
        {
            RemComp<ComplexInteractionComponent>(ent);
            ent.Comp.AddedComplexInteraction = false;
        }
    }

    private void OnPickup(Entity<SWDroidPlayerInteractionComponent> ent, ref PickupAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnOpenUi(Entity<SWDroidPlayerInteractionComponent> ent, ref UserOpenActivatableUIAttemptEvent args)
    {
        args.Cancel();
    }
}

using Content.Server.Construction;
using Content.Server.Construction.Components;
using Content.Shared._SW.SaberUnwelding;
using Content.Shared.CombatMode;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Components;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Toggleable;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;

using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Server._SW.SaberUnwelding;

public sealed partial class SWSaberUnweldingSystem : EntitySystem
{
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private WeldableSystem _weldable = default!;
    [Dependency] private ConstructionSystem _construction = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWSaberUnweldingComponent, AfterInteractEvent>(OnInteract);
        SubscribeLocalEvent<SWSaberUnweldingComponent, ItemToggledEvent>(OnToggled);
        SubscribeLocalEvent<SWSaberUnweldingComponent, HandDeselectedEvent>(OnDeselected);
        SubscribeLocalEvent<SWSaberUnweldingComponent, GotUnequippedHandEvent>(OnUnequipped);
        SubscribeLocalEvent<SWActiveSaberCutComponent, DoAfterAttemptEvent<SWSaberCutDoAfterEvent>>(OnAttempt);
        SubscribeLocalEvent<SWActiveSaberCutComponent, SWSaberCutDoAfterEvent>(OnFinished);
        SubscribeLocalEvent<SWActiveSaberCutComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<SWActiveSaberCutComponent, WeldableChangedEvent>(OnWeldChanged);
    }

    private void OnInteract(Entity<SWSaberUnweldingComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Target is not { } target || !args.CanReach)
            return;
        TryStart(target, args, HasComp<AirlockComponent>(target));
    }

    private void TryStart(EntityUid target, AfterInteractEvent args, bool door)
    {
        if (args.Handled || HasComp<SWActiveSaberCutComponent>(target) ||
            !TryComp<SWSaberUnweldingComponent>(args.Used, out var saber) ||
            saber.CuttingTarget != null || !ValidUser(target, args.User, args.Used))
            return;

        SWSaberCutStep? setting = null;
        int? edge = null;
        var seconds = saber.DoorDuration;
        if (door)
        {
            if (!ValidDoor(target, args.User, args.Used))
                return;
        }
        else
        {
            foreach (var candidate in saber.WallSteps)
            {
                if (!_construction.SWCanCutStep(target, candidate, out var index))
                    continue;
                setting = candidate;
                edge = index;
                seconds = candidate.Duration;
                break;
            }
            if (setting == null)
                return;
        }
        if (seconds <= 0)
            return;

        var active = AddComp<SWActiveSaberCutComponent>(target);
        active.User = args.User;
        active.Sword = args.Used;
        active.WallStep = setting;
        active.EdgeIndex = edge;
        var duration = TimeSpan.FromSeconds(seconds);
        var after = new DoAfterArgs(EntityManager, args.User, duration, new SWSaberCutDoAfterEvent(), target, target, args.Used)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            DamageThreshold = 0,
            NeedHand = true,
            AttemptFrequency = AttemptFrequency.EveryTick,
        };
        if (!_doAfter.TryStartDoAfter(after, out var id))
        {
            RemComp<SWActiveSaberCutComponent>(target);
            return;
        }
        // Instant do-afters may have completed and removed the active component synchronously.
        args.Handled = true;
        if (!TryComp<SWActiveSaberCutComponent>(target, out var current) || current != active)
            return;
        active.DoAfter = id;
        saber.CuttingTarget = target;
        var visual = AddComp<SWSaberCutComponent>(target);
        visual.Started = _timing.CurTime;
        visual.Duration = duration;
        visual.BladeColor = _appearance.TryGetData<Color>(args.Used, ToggleableVisuals.Color, out var color)
            ? color : Color.White;
        Dirty(target, visual);
        active.Sound = _audio.PlayPvs(saber.Sound, target, saber.Sound.Params.WithLoop(true))?.Entity;
        args.Handled = true;
    }

    private bool ValidUser(EntityUid target, EntityUid user, EntityUid sword)
    {
        return Exists(target) && Exists(user) && Exists(sword) &&
               HasComp<SWSaberUnweldingComponent>(sword) &&
               TryComp<ItemToggleComponent>(sword, out var toggle) && toggle.Activated &&
               _hands.GetActiveItem(user) == sword && !_combat.IsInCombatMode(user) &&
               _interaction.IsAccessible(user, target) && _interaction.InRangeUnobstructed(user, target);
    }

    private bool ValidDoor(EntityUid target, EntityUid user, EntityUid sword)
    {
        if (!HasComp<AirlockComponent>(target) || !TryComp<DoorComponent>(target, out var door) ||
            door.State is not (DoorState.Closed or DoorState.Denying) || !TryComp<WeldableComponent>(target, out var weld) || !weld.IsWelded)
            return false;
        var attempt = new WeldableAttemptEvent(user, sword);
        RaiseLocalEvent(target, attempt);
        return !attempt.Cancelled;
    }

    private bool IsValid(EntityUid target, SWActiveSaberCutComponent active)
    {
        if (!ValidUser(target, active.User, active.Sword))
            return false;
        return active.WallStep is { } step
            ? _construction.SWCanCutStep(target, step, out var edge) && edge == active.EdgeIndex
            : ValidDoor(target, active.User, active.Sword);
    }

    private void OnAttempt(Entity<SWActiveSaberCutComponent> ent, ref DoAfterAttemptEvent<SWSaberCutDoAfterEvent> args)
    {
        if (!IsValid(ent, ent.Comp))
            args.Cancel();
    }

    private void OnFinished(Entity<SWActiveSaberCutComponent> ent, ref SWSaberCutDoAfterEvent args)
    {
        var active = ent.Comp;
        var valid = !args.Cancelled && args.User == active.User && args.Used == active.Sword && IsValid(ent, active);
        var step = active.WallStep;
        var edge = active.EdgeIndex;
        RemComp<SWActiveSaberCutComponent>(ent);
        if (!valid)
            return;
        if (step != null && edge != null)
        {
            var interaction = new InteractUsingEvent(active.User, active.Sword, ent, Transform(ent).Coordinates);
            _construction.SWFinishCutStep(ent, step, edge.Value, interaction, args.DoAfter);
        }
        else
            _weldable.SetWeldedState(ent, false);
    }

    private void OnToggled(Entity<SWSaberUnweldingComponent> ent, ref ItemToggledEvent args)
    {
        if (!args.Activated)
            CancelCut(ent);
    }

    private void OnDeselected(Entity<SWSaberUnweldingComponent> ent, ref HandDeselectedEvent args) => CancelCut(ent);
    private void OnUnequipped(Entity<SWSaberUnweldingComponent> ent, ref GotUnequippedHandEvent args) => CancelCut(ent);

    private void CancelCut(Entity<SWSaberUnweldingComponent> ent)
    {
        if (ent.Comp.CuttingTarget is not { } target ||
            !TryComp<SWActiveSaberCutComponent>(target, out var active) || active.Sword != ent.Owner)
            return;
        _doAfter.Cancel(active.DoAfter);
    }
    private void OnWeldChanged(Entity<SWActiveSaberCutComponent> ent, ref WeldableChangedEvent args)
    {
        if (ent.Comp.WallStep == null)
            _doAfter.Cancel(ent.Comp.DoAfter);
    }

    private void OnShutdown(Entity<SWActiveSaberCutComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<SWSaberUnweldingComponent>(ent.Comp.Sword, out var saber) && saber.CuttingTarget == ent.Owner)
            saber.CuttingTarget = null;
        _audio.Stop(ent.Comp.Sound);
        RemComp<SWSaberCutComponent>(ent);
    }
}

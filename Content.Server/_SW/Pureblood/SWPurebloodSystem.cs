using Content.Shared._SW.Pureblood;
using Content.Shared.Actions;
using Content.Shared.Damage.Events;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;
namespace Content.Server._SW.Pureblood;

public sealed partial class SWPurebloodSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWPurebloodComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<SWPurebloodComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<SWPurebloodComponent, MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<SWPurebloodComponent, SWPurebloodRageActionEvent>(OnRage);
        SubscribeLocalEvent<SWPurebloodComponent, BeforeStaminaDamageEvent>(OnStaminaDamage);
    }

    private void OnInit(Entity<SWPurebloodComponent> ent, ref ComponentInit args)
    {
        _actions.AddAction(ent.Owner, ref ent.Comp.ActionEntity, ent.Comp.RageAction);
    }

    private void OnShutdown(Entity<SWPurebloodComponent> ent, ref ComponentShutdown args)
    {
        ent.Comp.Phase = SWPurebloodPhase.None;
        _movement.RefreshMovementSpeedModifiers(ent.Owner);
        _actions.RemoveAction(ent.Comp.ActionEntity);
    }

    private void OnMobState(Entity<SWPurebloodComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead || ent.Comp.Phase == SWPurebloodPhase.None)
            return;
        ent.Comp.Phase = SWPurebloodPhase.None;
        Dirty(ent);
        _movement.RefreshMovementSpeedModifiers(ent.Owner);
    }

    private void OnRage(Entity<SWPurebloodComponent> ent, ref SWPurebloodRageActionEvent args)
    {
        if (args.Handled || args.Performer != ent.Owner || ent.Comp.Phase != SWPurebloodPhase.None || !IsAlive(ent.Owner))
            return;
        ent.Comp.Phase = SWPurebloodPhase.Rage;
        Dirty(ent);
        ent.Comp.PhaseEnd = _timing.CurTime + TimeSpan.FromSeconds(ent.Comp.RageDuration);
        _movement.RefreshMovementSpeedModifiers(ent.Owner);
        Spawn(ent.Comp.RageEffect, Transform(ent.Owner).Coordinates);
        _audio.PlayPvs(ent.Comp.RageSound, ent.Owner);
        _popup.PopupEntity(Loc.GetString("sw-pureblood-rage-start"), ent.Owner, ent.Owner, PopupType.MediumCaution);
        args.Handled = true;
    }

    private void OnStaminaDamage(Entity<SWPurebloodComponent> ent, ref BeforeStaminaDamageEvent args)
    {
        if (ent.Comp.Phase == SWPurebloodPhase.Rage && args.Value > 0f)
            args.Value *= Math.Clamp(ent.Comp.StaminaDamageMultiplier, 0f, 1f);
    }

    private bool IsAlive(EntityUid uid) => TryComp<MobStateComponent>(uid, out var mob) && mob.CurrentState == MobState.Alive;
    public void NotifyDarkSideUse(EntityUid source)
    {
        if (!TryComp(source, out TransformComponent? transform) ||
            transform.MapID == Robust.Shared.Map.MapId.Nullspace)
            return;

        // The small recipient set is scanned only on a successful cast, never per tick.
        var query = EntityQueryEnumerator<SWPurebloodComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var listenerTransform))
        {
            if (uid == source || !IsAlive(uid) || _timing.CurTime < comp.EchoReady)
                continue;

            if (!listenerTransform.Coordinates.TryDistance(EntityManager, transform.Coordinates, out var distance) ||
                distance > comp.EchoRadius)
                continue;

            comp.EchoReady = _timing.CurTime + TimeSpan.FromSeconds(comp.EchoDelay);
            _popup.PopupEntity(Loc.GetString("sw-pureblood-dark-echo"), uid, uid, PopupType.Medium);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<SWPurebloodComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Phase == SWPurebloodPhase.None || _timing.CurTime < comp.PhaseEnd)
                continue;
            if (comp.Phase == SWPurebloodPhase.Rage)
            {
                comp.Phase = SWPurebloodPhase.Exhaustion;
                comp.PhaseEnd = _timing.CurTime + TimeSpan.FromSeconds(comp.ExhaustionDuration);
                _popup.PopupEntity(Loc.GetString("sw-pureblood-rage-exhaustion"), uid, uid, PopupType.MediumCaution);
            }
            else
            {
                comp.Phase = SWPurebloodPhase.None;
                _popup.PopupEntity(Loc.GetString("sw-pureblood-rage-end"), uid, uid, PopupType.Medium);
            }
            Dirty(uid, comp);
            _movement.RefreshMovementSpeedModifiers(uid);
        }
    }
}

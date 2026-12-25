using System;
using System.Numerics;
using Content.Shared._SW.SaberEffects;
using Content.Shared._SW.ForceAbilities;
using Content.Shared._SW.ForceAbilities.SWMeleeWeaponSystem;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Damage.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Tag;
using Content.Shared.Toggleable;
using Content.Shared.Weapons.Reflect;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.Force.Systems;

public sealed partial class SWMeleeWeaponSystem
{
    [Dependency] private SharedHandsSystem _saberHands = default!;
    [Dependency] private SharedAppearanceSystem _saberAppearance = default!;
    [Dependency] private SharedTransformSystem _saberTransform = default!;
    [Dependency] private TagSystem _saberTag = default!;
    [Dependency] private ItemToggleSystem _saberToggle = default!;
    private static readonly ProtoId<TagPrototype> SaberTag = "SWEnergySwordTag";

    private void InitializeSaberEffects()
    {
        SubscribeLocalEvent<SWWeaponBlockComponent, SWSaberReflectionSucceededEvent>(OnReflectionSucceeded);
        SubscribeLocalEvent<DamageableComponent, AttackedEvent>(OnSaberStrike);
    }

    private bool IsActiveSaber(EntityUid weapon) =>
        _saberTag.HasTag(weapon, SaberTag) && _saberToggle.IsActivated(weapon);

    private Color GetBladeColor(EntityUid weapon) =>
        _saberAppearance.TryGetData<Color>(weapon, ToggleableVisuals.Color, out var color) ? color : Color.White;

    protected override void OnSuccessfulMeleeBlock(EntityUid weapon, EntityUid defender, EntityUid attackingWeapon, EntityUid attacker)
    {
        if (!IsActiveSaber(weapon))
            return;

        var target = _saberTransform.GetMapCoordinates(defender);
        var source = _saberTransform.GetMapCoordinates(attacker);
        if (target.MapId != source.MapId || target.MapId == MapId.Nullspace)
            return;

        var delta = target.Position - source.Position;
        var direction = delta.LengthSquared() > 0.0001f ? Vector2.Normalize(delta) : Vector2.UnitX;
        var contact = new MapCoordinates(target.Position - direction * MathF.Min(0.55f, delta.Length() / 2f), target.MapId);
        var clash = IsActiveSaber(attackingWeapon);
        SendImpact(defender, contact, direction, -direction, clash ? SWSaberImpactKind.Saber : SWSaberImpactKind.Physical,
            GetBladeColor(weapon), clash ? GetBladeColor(attackingWeapon) : null, weapon, clash ? attackingWeapon : null);
    }

    private void OnSaberStrike(Entity<DamageableComponent> ent, ref AttackedEvent args)
    {
        if (!IsActiveSaber(args.Used) ||
            !_saberHands.TryGetActiveItem(args.User, out var held) || held != args.Used)
            return;

        var target = _saberTransform.GetMapCoordinates(ent.Owner);
        var source = _saberTransform.GetMapCoordinates(args.User);
        if (target.MapId != source.MapId || target.MapId == MapId.Nullspace)
            return;

        var delta = target.Position - source.Position;
        var direction = delta.LengthSquared() > 0.0001f ? Vector2.Normalize(delta) : Vector2.UnitX;
        var contact = new MapCoordinates(target.Position - direction * MathF.Min(0.35f, delta.Length() / 2f), target.MapId);
        SendImpact(ent.Owner, contact, direction, -direction, SWSaberImpactKind.Strike, GetBladeColor(args.Used), null, args.Used, null);
    }

    private void OnReflectionSucceeded(Entity<SWWeaponBlockComponent> ent, ref SWSaberReflectionSucceededEvent args)
    {
        if (!IsActiveSaber(ent.Owner) || (args.Type & ReflectType.Energy) == 0)
            return;

        var origin = ent.Comp.CurrentUser ?? ent.Owner;
        var target = _saberTransform.GetMapCoordinates(origin);
        if (target.MapId == MapId.Nullspace)
            return;

        var incoming = args.Incoming.LengthSquared() > 0.0001f ? Vector2.Normalize(args.Incoming) : Vector2.UnitX;
        var outgoing = args.Outgoing.LengthSquared() > 0.0001f ? Vector2.Normalize(args.Outgoing) : -incoming;
        var contact = args.Contact is { } hit && hit.MapId == target.MapId
            ? hit : new MapCoordinates(target.Position - incoming * 0.34f, target.MapId);
        SendImpact(origin, contact, incoming, outgoing, SWSaberImpactKind.Blaster, GetBladeColor(ent.Owner), null, ent.Owner, null);
    }

    private void SendImpact(EntityUid anchorEntity, MapCoordinates point, Vector2 incoming, Vector2 outgoing,
        SWSaberImpactKind kind, Color color, Color? otherColor, EntityUid weapon, EntityUid? otherWeapon)
    {
        var xform = Transform(anchorEntity);
        if ((xform.GridUid ?? xform.MapUid) is not { } anchor)
            return;

        var position = _saberTransform.ToCoordinates(anchor, point);
        var ev = new SWSaberImpactEvent(GetNetCoordinates(position), incoming.ToAngle(), outgoing.ToAngle(), kind, color, otherColor, GetNetEntity(weapon), otherWeapon is { } other ? GetNetEntity(other) : null);
        RaiseNetworkEvent(ev, Filter.Pvs(position, entityMan: EntityManager));
    }
}

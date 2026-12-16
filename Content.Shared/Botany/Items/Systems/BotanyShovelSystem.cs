using Content.Shared._SW.ZLevels; // SW
using Content.Shared.Botany.Components;
using Content.Shared.Botany.Events;
using Content.Shared.Botany.Systems;
using Content.Shared.Burial.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Shared.Player;

namespace Content.Shared.Botany.Items.Systems;

/// <summary>
/// System for using a shovel on a plant.
/// </summary>
public sealed partial class BotanyShovelSystem : EntitySystem
{
    [Dependency] private PlantSystem _plant = default!;
    [Dependency] private PlantTraySystem _plantTray = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    [Dependency] private EntityQuery<PlantTrayComponent> _trayQuery;

    [SubscribeLocalEvent]
    private void OnAfterInteract(Entity<ShovelComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach)
            return;

        if (args.Target is { } target && _trayQuery.HasComp(target))
        {
            var ev = new TrayShovelAttemptEvent(ent, args.User);
            RaiseLocalEvent(target, ref ev);
            args.Handled = true;
            return;
        }

        // SW start - let opted-in Z-level excavation handle unclaimed shovel interactions
        var excavation = new SWZShovelInteractEvent(args);
        RaiseLocalEvent(ent.Owner, ref excavation);
        // SW end
    }

    [SubscribeLocalEvent]
    private void OnTrayShovelAttempt(Entity<PlantTrayComponent> ent, ref TrayShovelAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        if (!_plantTray.TryGetPlant(ent.AsNullable(), out var plantUid))
        {
            _popup.PopupCursor(
                Loc.GetString("plant-shovel-component-no-plant-popup", ("name", ent.Owner)),
                args.User);
            return;
        }

        _popup.PopupCursor(
            Loc.GetString("plant-shovel-component-remove-plant-popup", ("name", ent.Owner)),
            args.User,
            PopupType.Medium);
        _popup.PopupEntity(
            Loc.GetString("plant-shovel-component-remove-plant-others-popup",
                ("name", Identity.Entity(args.User, EntityManager))),
            ent.Owner,
            Filter.PvsExcept(args.User),
            true);

        _plant.RemovePlant(plantUid.Value);
    }
}

using Content.Shared.DeviceLinking.Components;
using Content.Shared._SW.Economy;
using Content.Shared._SW.UserInterface;
using Robust.Shared.Map;
using Content.Server._SW.FinanceConsole;
using Content.Server._SW.TurretConsole;
using Content.Server.Cargo.Components;
using Content.Server.Popups;
using Content.Shared._SW.Economy.BankSystem;
using Content.Shared._SW.Economy.Messages;
using Content.Shared._SW.Economy.Prototypes;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Coordinates;
using Content.Shared.DeviceLinking;
using Content.Shared.DeviceLinking.Events;
using Content.Shared.Popups;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Toolshed.Commands.Math;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Content.Server._SW.Economy.BuyConsole;

public sealed partial class SWBuyConsoleSystem : EntitySystem
{
    [Dependency] SWBasePayableConsoleSystem _swPayable = default!;
    [Dependency] SWSharedBankSystem _sWSharedBankSystem = default!;
    [Dependency] private UserInterfaceSystem _uiSystem = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private SharedTransformSystem _sharedTransform = default!;
    [Dependency] private PopupSystem _popup = default!;
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SWBuyConsoleComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<SWBuyConsoleComponent, SWTryPurchaseMessage>(OnTryPurchase);
    }

    private void OnMapInit(Entity<SWBuyConsoleComponent> ent, ref MapInitEvent args)
    {
        var comp = EnsureComp<SWBankAccountContainerComponent>(ent);
        foreach (var id in ent.Comp.AllowedCurrencies)
        {
            comp.CurrentAmount[id] = 0f;
        }
        var markets = ent.Comp.AllowedMarkets;
        var products = ent.Comp.ExtraProducts.ToHashSet();
        foreach (var product in _prototypeManager.EnumeratePrototypes<SWCargoProductPrototype>())
        {
            if (!markets.Contains(product.Group))
                continue;

            products.Add(product.ID);
        }
        ent.Comp.AvailableProducts = products;
        ent.Comp.SpireProductsAvailable = HasSpireAccess(ent, ent.Comp);
        UpdateInterface(ent);
    }

    public List<EntityUid> GetPallets(Entity<SWBuyConsoleComponent> ent)
    {
        var comp = Comp<DeviceLinkSourceComponent>(ent);

        var outputs = comp.Outputs;

        if (outputs.TryGetValue(ent.Comp.Port, out var pallets))
        {
            return pallets.ToList();
        }

        return new List<EntityUid>();
    }
    private float _spireRefreshTimer;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _spireRefreshTimer += frameTime;
        if (_spireRefreshTimer >= 1f)
        {
            _spireRefreshTimer = 0f;
            RefreshSpireProducts();
        }
        var query = EntityQueryEnumerator<SWBuyConsoleComponent, SWBankAccountAccessorComponent>();
        while (query.MoveNext(out var uid, out var buyComp, out var comp))
        {
            if (comp.AccountInterfaceRequiresUpdate && comp.Account != null)
            {
                UpdateInterface(new Entity<SWBuyConsoleComponent>(uid, buyComp));
                comp.AccountInterfaceRequiresUpdate = false;
            }
        }
    }
    public void RefreshSpireProducts(EntityUid? excluded = null)
    {
        var consoles = EntityQueryEnumerator<SWBuyConsoleComponent>();
        while (consoles.MoveNext(out var uid, out var comp))
        {
            if (comp.SpireProducts.Count == 0)
                continue;
            var available = HasSpireAccess(uid, comp, excluded);
            if (available == comp.SpireProductsAvailable)
                continue;
            comp.SpireProductsAvailable = available;
            UpdateInterface((uid, comp));
        }
    }

    private bool HasSpireAccess(EntityUid console, SWBuyConsoleComponent comp, EntityUid? excluded = null)
    {
        if (comp.RequiredSpireCount <= 0 || !TryComp<SWConsoleFactionComponent>(console, out var faction) ||
            string.IsNullOrEmpty(comp.SpireFaction) || faction.Faction != comp.SpireFaction)
            return false;
        var map = _sharedTransform.GetMapId(console);
        if (map == MapId.Nullspace)
            return false;
        var count = 0;
        var spires = EntityQueryEnumerator<SWFactionSpireComponent>();
        while (spires.MoveNext(out var uid, out var spire))
        {
            if (uid == excluded || spire.OwnerFaction != faction.Faction || _sharedTransform.GetMapId(uid) != map)
                continue;
            if (++count >= comp.RequiredSpireCount)
                return true;
        }
        return false;
    }

    private void UpdateInterface(Entity<SWBuyConsoleComponent> ent)
    {
        var state = new SWBuyConsoleBounderUserInterfaceState();
        state.CurrentAmount = _swPayable.GetBalance(ent.Owner);
        state.Products = ent.Comp.AvailableProducts.ToList();
        if (ent.Comp.SpireProductsAvailable)
            state.SpireProducts = ent.Comp.SpireProducts.ToList();
        state.Currencies = ent.Comp.AllowedCurrencies.ToList();
        state.MaxOrderAmount = ent.Comp.MaxOrderAmount;
        _uiSystem.SetUiState(ent.Owner, SWBuyConsoleUIKey.Key, state);
    }

    private void OnTryPurchase(Entity<SWBuyConsoleComponent> ent, ref SWTryPurchaseMessage args)
    {
        if (!TryComp<SWBankAccountAccessorComponent>(ent, out var accComp))
        {
            return;
        }
        if (accComp.Account == null)
        {
            _swPayable.Refuse(args.Actor, "sw-console-no-account");
            return;
        }
        if (args.Amount <= 0 || args.Amount > ent.Comp.MaxOrderAmount)
        {
            _popup.PopupCursor(Loc.GetString("sw-economy-order-invalid-amount", ("max", ent.Comp.MaxOrderAmount)),
                args.Actor,
                PopupType.Medium);
            return;
        }
        var special = ent.Comp.SpireProducts.Contains(args.CargoProductId);
        if (special && !HasSpireAccess(ent, ent.Comp))
        {
            ent.Comp.SpireProductsAvailable = false;
            UpdateInterface(ent);
            _swPayable.Refuse(args.Actor, "sw-economy-order-unavailable");
            return;
        }
        if (!special && !ent.Comp.AvailableProducts.Contains(args.CargoProductId))
        {
            _swPayable.Refuse(args.Actor, "sw-economy-order-unavailable");
            return;
        }
        var account = accComp.Account.Value;
        var proto = _prototypeManager.Index(args.CargoProductId);
        Dictionary<ProtoId<SWCurrencyPrototype>, float> totalCost = new Dictionary<ProtoId<SWCurrencyPrototype>, float>();
        foreach (var (currency, cost) in proto.Cost)
        {
            totalCost[currency] = cost * args.Amount;
        }
        _sWSharedBankSystem.FillCurrencies(
            proto.PaymentCurrencies.Count > 0 ? proto.PaymentCurrencies : ent.Comp.AllowedCurrencies, ref totalCost);
        if (_sWSharedBankSystem.TryPayAny(totalCost, account.Comp.CurrentAmount))
        {
            SpawnEntities(ent, proto.Product, args.Amount);
            _uiSystem.ServerSendUiMessage(ent.Owner, args.UiKey, new SWConsoleActionSucceededMessage(SWConsoleAction.Purchase), args.Actor);
        }
        else
        {
            _swPayable.Refuse(args.Actor, "sw-economy-not-enough-money");
        }
        UpdateInterface(ent);
    }

    private void SpawnEntities(Entity<SWBuyConsoleComponent> ent, string proto, int amount)
    {
        var pallets = GetPallets(ent);
        var size = pallets.Count;
        if (size != 0)
        {
            for (int i = 0; i < amount; i++)
            {
                var coords = _sharedTransform.ToMapCoordinates(pallets[i % size].ToCoordinates());
                Spawn(proto, coords);
            }
        }
        else
        {
            for (int _ = 0; _ < amount; _++)
            {
                var coords = _sharedTransform.ToMapCoordinates(ent.Owner.ToCoordinates());
                Spawn(proto, coords);
            }
        }
    }
}

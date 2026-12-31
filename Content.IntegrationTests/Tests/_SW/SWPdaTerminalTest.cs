#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._SW.Economy.PersonalBank;
using Content.Server._SW.QuestBoard;
using Content.Shared._SW.PDA;
using Content.Shared._SW.QuestBoard;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Content.Shared.Stacks;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._SW;

/// <summary>
/// Covers PDA faction inheritance, bank card state and quest board terminal operations.
/// </summary>
[TestFixture]
public sealed class SWPdaTerminalTest
{
    [Test]
    public async Task ChassisInheritFactionAndStyleAndCardsResolveMismatch()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var ui = server.System<UserInterfaceSystem>();
        var itemSlots = server.System<ItemSlotsSystem>();
        var protoMan = server.ResolveDependency<IPrototypeManager>();

        await server.WaitAssertion(() =>
        {
            var concrete = protoMan.EnumeratePrototypes<EntityPrototype>()
                .Where(proto => proto.ID.StartsWith("SWPDA") && !proto.Abstract)
                .ToList();
            Assert.That(concrete, Is.Not.Empty);

            foreach (var proto in concrete)
            {
                var pda = entMan.SpawnEntity(proto.ID, map.GridCoords);
                var terminal = entMan.GetComponent<SWPdaTerminalComponent>(pda);
                var factionName = (string) terminal.FactionName;
                Assert.That(factionName, Does.StartWith("sw-pda-faction-"), proto.ID);
                var suffix = factionName["sw-pda-faction-".Length..];
                var expectedFaction = suffix switch
                {
                    "empire" or "sobrik" or "intelligence" or "sith" => "EmpireFaction",
                    "republic" or "havok" or "jedi" or "rebel" => "RepublicFaction",
                    "mandalorian" => "MandalorianFaction",
                    "blacksun" => "BlackSunFaction",
                    "exchange" => "ExchangeFaction",
                    "civilian" => string.Empty,
                    _ => throw new AssertionException($"Unknown PDA faction suffix {suffix} on {proto.ID}."),
                };

                Assert.That(terminal.FactionStyleId, Is.EqualTo(suffix), proto.ID);
                Assert.That(terminal.FactionId, Is.EqualTo(expectedFaction), proto.ID);
                Assert.That(terminal.FactionSilkColor, Is.Not.EqualTo(Color.White), proto.ID);
                entMan.DeleteEntity(pda);
            }

            void AssertCardFaction(string pdaProto, string cardProto, bool expectMismatch)
            {
                var pda = entMan.SpawnEntity(pdaProto, map.GridCoords);
                // Role PDAs spawn with their job card already in the id slot.
                if (itemSlots.TryGetSlot(pda, PdaComponent.PdaIdSlotId, out var idSlot) && idSlot.Item != null)
                    Assert.That(itemSlots.TryEject(pda, idSlot, null, out _), Is.True);
                var card = entMan.SpawnEntity(cardProto, map.GridCoords);
                Assert.That(itemSlots.TryInsert(pda, PdaComponent.PdaIdSlotId, card, null), Is.True,
                    $"Could not insert {cardProto} into {pdaProto}.");
                var actor = entMan.SpawnEntity("MobHuman", map.GridCoords);
                ui.OpenUi(pda, SWPdaUiKey.Key, actor);
                Assert.That(ui.TryGetUiState<SWPdaBoundUserInterfaceState>(pda, SWPdaUiKey.Key, out var state), Is.True);
                Assert.That(state!.IdInfo.CardFactionName, Is.Not.Null, $"{cardProto} has no matching faction.");
                Assert.That(state.IdInfo.CardFactionMismatch, Is.EqualTo(expectMismatch),
                    $"{pdaProto} with {cardProto}.");
                Assert.That(state.IdInfo.CardFactionColor, Is.Not.EqualTo("#ffffff"), $"{cardProto} faction colour.");
            }

            AssertCardFaction("SWPDARepublicPilot", "SWIDCardRepublicPilot", false);
            AssertCardFaction("SWPDAEmpireEngineer", "SWIDCardEmpireEngineer", false);
            AssertCardFaction("SWPDAEmpireEngineer", "SWIDCardRepublicEngineer", true);
            AssertCardFaction("SWPDASobrikCaptain", "SWIDCardEmpireSoldier", false);
            AssertCardFaction("SWPDASith", "SWIDCardEmpireSoldier", false);
            AssertCardFaction("SWPDARebelLeader", "SWIDCardRepublicSoldier", false);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BalanceFollowsInsertedBankCardAndUpdatesImmediately()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var ui = server.System<UserInterfaceSystem>();
        var itemSlots = server.System<ItemSlotsSystem>();

        await server.WaitAssertion(() =>
        {
            var coords = map.GridCoords;
            var pda = entMan.SpawnEntity("SWPDAFactionEmpire", coords);
            var actor = entMan.SpawnEntity("MobHuman", coords);
            ui.OpenUi(pda, SWPdaUiKey.Key, actor);

            Assert.That(ui.TryGetUiState<SWPdaBoundUserInterfaceState>(pda, SWPdaUiKey.Key, out var initial), Is.True);
            Assert.That(initial!.HasBankCard, Is.False);
            var initialRevision = initial.BankCardRevision;

            // Balance is sent as a targeted BUI message and must never live in the replicated UI state.
            Assert.That(typeof(SWPdaBoundUserInterfaceState).GetField("Balance"), Is.Null);
            Assert.That(typeof(SWPdaBoundUserInterfaceState).GetField("CurrencyShortName"), Is.Null);

            var card = entMan.SpawnEntity("SWPersonalBankCard", coords);
            var accountHolder = entMan.SpawnEntity("MobHuman", coords);
            entMan.GetComponent<SWPersonalBankCardComponent>(card).Mind = accountHolder;
            var account = entMan.EnsureComponent<SWPersonalBankAccountComponent>(accountHolder);
            account.Card = card;
            account.Balance = 4321;
            account.Currency = "SWEmpireCreditCurrency";

            Assert.That(itemSlots.TryInsert(pda, PdaComponent.PdaBankSlotId, card, null), Is.True);
            Assert.That(ui.TryGetUiState<SWPdaBoundUserInterfaceState>(pda, SWPdaUiKey.Key, out var withCard), Is.True);
            Assert.That(withCard!.HasBankCard, Is.True);
            Assert.That(withCard.BankCardRevision, Is.GreaterThan(initialRevision));
            var withCardRevision = withCard.BankCardRevision;

            Assert.That(itemSlots.TryEject(pda, PdaComponent.PdaBankSlotId, null, out var ejected), Is.True);
            Assert.That(ejected, Is.EqualTo(card));
            Assert.That(ui.TryGetUiState<SWPdaBoundUserInterfaceState>(pda, SWPdaUiKey.Key, out var afterEject), Is.True);
            Assert.That(afterEject!.HasBankCard, Is.False);
            Assert.That(afterEject.BankCardRevision, Is.GreaterThan(withCardRevision));
            var afterEjectRevision = afterEject.BankCardRevision;

            // A card whose linked account points at another card must not show its balance.
            var unlinkedCard = entMan.SpawnEntity("SWPersonalBankCard", coords);
            var unlinkedHolder = entMan.SpawnEntity("MobHuman", coords);
            entMan.GetComponent<SWPersonalBankCardComponent>(unlinkedCard).Mind = unlinkedHolder;
            var unlinked = entMan.EnsureComponent<SWPersonalBankAccountComponent>(unlinkedHolder);
            unlinked.Card = accountHolder;
            unlinked.Balance = 9999;
            Assert.That(itemSlots.TryInsert(pda, PdaComponent.PdaBankSlotId, unlinkedCard, null), Is.True);
            Assert.That(ui.TryGetUiState<SWPdaBoundUserInterfaceState>(pda, SWPdaUiKey.Key, out var afterInvalid), Is.True);
            Assert.That(afterInvalid!.HasBankCard, Is.False);
            Assert.That(afterInvalid.BankCardRevision, Is.GreaterThan(afterEjectRevision));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task QuestListIsSharedAcrossBoardsAndEmptyWithoutBoards()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var ui = server.System<UserInterfaceSystem>();
        EntityUid boardA = default;
        EntityUid boardB = default;
        var starterCount = 0;

        await server.WaitAssertion(() =>
        {
            boardA = entMan.SpawnEntity("SWQuestBoard", map.GridCoords);
            boardB = entMan.SpawnEntity("SWQuestBoard", map.GridCoords.Offset(new Vector2(20, 0)));
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var boardComp = entMan.GetComponent<SWQuestBoardComponent>(boardA);
            starterCount = boardComp.Starters.Count;
            Assert.That(starterCount, Is.GreaterThan(0));

            var pda = entMan.SpawnEntity("SWPDAFactionRepublic", map.GridCoords);
            var actor = entMan.SpawnEntity("MobHuman", map.GridCoords);
            ui.OpenUi(pda, SWPdaUiKey.Key, actor);
            Assert.That(ui.TryGetUiState<SWPdaBoundUserInterfaceState>(pda, SWPdaUiKey.Key, out var state), Is.True);
            Assert.That(state!.Quests, Has.Count.EqualTo(starterCount), "Two boards must not duplicate shared quests.");
            Assert.That(state.Quests.Select(quest => quest.Id).Distinct().Count(), Is.EqualTo(starterCount));

            entMan.DeleteEntity(boardA);
            entMan.DeleteEntity(boardB);
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var pda = entMan.SpawnEntity("SWPDAFactionRepublic", map.GridCoords);
            var actor = entMan.SpawnEntity("MobHuman", map.GridCoords);
            ui.OpenUi(pda, SWPdaUiKey.Key, actor);
            Assert.That(ui.TryGetUiState<SWPdaBoundUserInterfaceState>(pda, SWPdaUiKey.Key, out var state), Is.True);
            Assert.That(state!.Quests, Is.Empty, "No boards means no quests in the terminal.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TerminalQuestActionsUseNearbyBoardAndPayOnce()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var boardSystem = server.System<SWQuestBoardSystem>();
        var transform = server.System<SharedTransformSystem>();
        var interaction = server.System<SharedInteractionSystem>();
        var inventory = server.System<InventorySystem>();
        var itemSlots = server.System<ItemSlotsSystem>();

        EntityUid boardA = default;
        EntityUid boardB = default;
        EntityUid palletA = default;
        EntityUid palletB = default;
        EntityUid actor = default;

        void StandBeside(EntityUid body, EntityUid target)
        {
            var center = entMan.GetComponent<TransformComponent>(target).Coordinates;
            foreach (var offset in new[] { new Vector2(0, -1), new Vector2(0, 1), new Vector2(-1, 0), new Vector2(1, 0) })
            {
                transform.SetCoordinates(body, center.Offset(offset));
                if (interaction.InRangeUnobstructed(body, target, range: SharedInteractionSystem.InteractionRange))
                    return;
            }

            Assert.Fail($"No reachable floor beside {entMan.ToPrettyString(target)}");
        }

        await server.WaitAssertion(() =>
        {
            var coordsA = map.GridCoords;
            var coordsB = map.GridCoords.Offset(new Vector2(12, 0));
            boardA = entMan.SpawnEntity("SWQuestBoard", coordsA);
            boardB = entMan.SpawnEntity("SWQuestBoard", coordsB);
            entMan.GetComponent<SWQuestBoardComponent>(boardA).BoardPalletFaction = "EmpireFaction";
            entMan.GetComponent<SWQuestBoardComponent>(boardB).BoardPalletFaction = "RepublicFaction";
            palletA = entMan.SpawnEntity("SWCargoPalletEmpire", coordsA.Offset(new Vector2(3, 0)));
            palletB = entMan.SpawnEntity("SWCargoPalletRepublic", coordsB.Offset(new Vector2(3, 0)));

            actor = entMan.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(40, 0)));
            var pda = entMan.SpawnEntity("SWPDAFactionRepublic", map.GridCoords.Offset(new Vector2(40, 0)));
            var card = entMan.SpawnEntity("SWIDCardRepublicSoldier", map.GridCoords.Offset(new Vector2(40, 0)));
            Assert.That(itemSlots.TryInsert(pda, PdaComponent.PdaIdSlotId, card, null), Is.True);
            Assert.That(inventory.TryEquip(actor, pda, "id", silent: true, force: true), Is.True);
        });
        await pair.RunTicksSync(2);

        var questId = 0;
        var quest = default(SWQuestRecord)!;
        await server.WaitAssertion(() =>
        {
            var boardComp = entMan.GetComponent<SWQuestBoardComponent>(boardA);
            quest = boardComp.Quests.First(record => record.ItemProto == "SWStormCaller");
            questId = quest.Id;
            Assert.That(quest.Needed, Is.EqualTo(1));

            // Far from every board: taking must be rejected.
            Assert.That(boardSystem.TryFindNearbyBoard(actor, out _), Is.False);
            boardSystem.TakeQuestFromTerminal(actor, questId);
            Assert.That(quest.TakersNetEntities, Is.Empty, "A distant terminal must not take quests.");
        });

        await server.WaitAssertion(() =>
        {
            StandBeside(actor, boardB);
            Assert.That(boardSystem.TryFindNearbyBoard(actor, out var nearby), Is.True);
            Assert.That(nearby.Owner, Is.EqualTo(boardB), "The nearest reachable board must be selected.");
            boardSystem.TakeQuestFromTerminal(actor, questId);
            Assert.That(quest.TakersNetEntities, Contains.Item(entMan.GetNetEntity(actor)));
            Assert.That(quest.Takers, Has.Count.EqualTo(1));

            // Put the required item on the selected board's pallet.
            var palletCoords = entMan.GetComponent<TransformComponent>(palletB).Coordinates;
            entMan.SpawnEntity("SWStormCaller", palletCoords);
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            // Moving away must reject completion and leave the quest open.
            transform.SetCoordinates(actor, map.GridCoords.Offset(new Vector2(60, 0)));
            Assert.That(boardSystem.TryFindNearbyBoard(actor, out _), Is.False);
            boardSystem.CompleteQuestFromTerminal(actor, questId);
            Assert.That(quest.Closed, Is.False, "A distant terminal must not complete quests.");
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            StandBeside(actor, boardB);
            Assert.That(boardSystem.TryFindNearbyBoard(actor, out var nearby), Is.True);
            Assert.That(nearby.Owner, Is.EqualTo(boardB));

            var stacksBefore = new HashSet<EntityUid>();
            var stacks = entMan.EntityQueryEnumerator<StackComponent>();
            while (stacks.MoveNext(out var stackUid, out _))
                stacksBefore.Add(stackUid);

            boardSystem.CompleteQuestFromTerminal(actor, questId);
            Assert.That(quest.Closed, Is.True, "The nearby board accepts the turn-in.");

            var spawnedStacks = new List<(EntityUid Uid, StackComponent Stack)>();
            stacks = entMan.EntityQueryEnumerator<StackComponent>();
            while (stacks.MoveNext(out var stackUid, out var stack))
            {
                if (!stacksBefore.Contains(stackUid))
                    spawnedStacks.Add((stackUid, stack));
            }

            Assert.That(spawnedStacks, Has.Count.EqualTo(1), "Exactly one reward stack must spawn.");
            Assert.That(spawnedStacks[0].Stack.Count, Is.EqualTo(quest.CashReward));
            var rewardPosition = transform.GetWorldPosition(spawnedStacks[0].Uid);
            var boardBPosition = transform.GetWorldPosition(boardB);
            var boardAPosition = transform.GetWorldPosition(boardA);
            Assert.That(Vector2.Distance(rewardPosition, boardBPosition), Is.LessThan(0.5f),
                "The reward spawns at the board that accepted the turn-in.");
            Assert.That(Vector2.Distance(rewardPosition, boardAPosition), Is.GreaterThan(5f));

            // Repeated turn-in must not mint a second reward.
            boardSystem.CompleteQuestFromTerminal(actor, questId);
            var stacksAfter = new List<EntityUid>();
            stacks = entMan.EntityQueryEnumerator<StackComponent>();
            while (stacks.MoveNext(out var stackUid, out _))
            {
                if (!stacksBefore.Contains(stackUid))
                    stacksAfter.Add(stackUid);
            }

            Assert.That(stacksAfter, Has.Count.EqualTo(1), "A closed quest cannot pay twice.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BoardProgressIsPerBoardAndTurnInPaysOnce()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var ui = server.System<UserInterfaceSystem>();
        var boardSystem = server.System<SWQuestBoardSystem>();
        var transform = server.System<SharedTransformSystem>();
        var interaction = server.System<SharedInteractionSystem>();
        var inventory = server.System<InventorySystem>();
        var itemSlots = server.System<ItemSlotsSystem>();

        EntityUid boardA = default;
        EntityUid boardB = default;
        EntityUid palletA = default;
        EntityUid palletB = default;
        EntityUid actor = default;
        EntityUid pda = default;
        var questId = 0;

        void StandBeside(EntityUid body, EntityUid target)
        {
            var center = entMan.GetComponent<TransformComponent>(target).Coordinates;
            foreach (var offset in new[] { new Vector2(0, -1), new Vector2(0, 1), new Vector2(-1, 0), new Vector2(1, 0) })
            {
                transform.SetCoordinates(body, center.Offset(offset));
                if (interaction.InRangeUnobstructed(body, target, range: SharedInteractionSystem.InteractionRange))
                    return;
            }

            Assert.Fail($"No reachable floor beside {entMan.ToPrettyString(target)}");
        }

        HashSet<EntityUid> RewardStacks()
        {
            var result = new HashSet<EntityUid>();
            var stacks = entMan.EntityQueryEnumerator<StackComponent>();
            while (stacks.MoveNext(out var stackUid, out _))
                result.Add(stackUid);
            return result;
        }

        await server.WaitAssertion(() =>
        {
            var coordsA = map.GridCoords;
            var coordsB = map.GridCoords.Offset(new Vector2(12, 0));
            boardA = entMan.SpawnEntity("SWQuestBoard", coordsA);
            boardB = entMan.SpawnEntity("SWQuestBoard", coordsB);
            entMan.GetComponent<SWQuestBoardComponent>(boardA).BoardPalletFaction = "EmpireFaction";
            entMan.GetComponent<SWQuestBoardComponent>(boardB).BoardPalletFaction = "RepublicFaction";
            palletA = entMan.SpawnEntity("SWCargoPalletEmpire", coordsA.Offset(new Vector2(3, 0)));
            palletB = entMan.SpawnEntity("SWCargoPalletRepublic", coordsB.Offset(new Vector2(3, 0)));

            actor = entMan.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(40, 0)));
            pda = entMan.SpawnEntity("SWPDAFactionRepublic", map.GridCoords.Offset(new Vector2(40, 0)));
            var card = entMan.SpawnEntity("SWIDCardRepublicSoldier", map.GridCoords.Offset(new Vector2(40, 0)));
            Assert.That(itemSlots.TryInsert(pda, PdaComponent.PdaIdSlotId, card, null), Is.True);
            Assert.That(inventory.TryEquip(actor, pda, "id", silent: true, force: true), Is.True);
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var boardComp = entMan.GetComponent<SWQuestBoardComponent>(boardA);
            var quest = boardComp.Quests.First(record => record.ItemProto == "SWFarnelDatapad");
            questId = quest.Id;
            Assert.That(quest.Needed, Is.EqualTo(3));

            StandBeside(actor, boardA);
            boardSystem.TakeQuestFromTerminal(actor, questId);
            Assert.That(quest.TakersNetEntities, Contains.Item(entMan.GetNetEntity(actor)));
        });

        EntityUid movedItem = default;
        await server.WaitAssertion(() =>
        {
            // 2+1 split across the two boards must not count as 3/3 on either board.
            var palletACoords = entMan.GetComponent<TransformComponent>(palletA).Coordinates;
            var palletBCoords = entMan.GetComponent<TransformComponent>(palletB).Coordinates;
            entMan.SpawnEntity("SWFarnelDatapad", palletACoords);
            entMan.SpawnEntity("SWFarnelDatapad", palletACoords);
            movedItem = entMan.SpawnEntity("SWFarnelDatapad", palletBCoords);

            ui.OpenUi(pda, SWPdaUiKey.Key, actor);
            Assert.That(ui.TryGetUiState<SWPdaBoundUserInterfaceState>(pda, SWPdaUiKey.Key, out var pdaState), Is.True);
            Assert.That(pdaState!.Quests.First(q => q.Id == questId).Collected, Is.EqualTo(2),
                "The terminal must only count items on the nearest board's pallet.");
            ui.CloseUi(pda, SWPdaUiKey.Key, actor);

            ui.OpenUi(boardA, SWQuestBoardUiKey.Key, actor);
            Assert.That(ui.TryGetUiState<SWQuestBoardState>(boardA, SWQuestBoardUiKey.Key, out var stateA), Is.True);
            Assert.That(stateA!.Quests.First(q => q.Id == questId).Collected, Is.EqualTo(2));
            ui.CloseUi(boardA, SWQuestBoardUiKey.Key, actor);

            StandBeside(actor, boardB);
            ui.OpenUi(boardB, SWQuestBoardUiKey.Key, actor);
            Assert.That(ui.TryGetUiState<SWQuestBoardState>(boardB, SWQuestBoardUiKey.Key, out var stateB), Is.True);
            Assert.That(stateB!.Quests.First(q => q.Id == questId).Collected, Is.EqualTo(1));
            ui.CloseUi(boardB, SWQuestBoardUiKey.Key, actor);

            var rewardsBefore = RewardStacks();
            var quest = entMan.GetComponent<SWQuestBoardComponent>(boardA).Quests.First(q => q.Id == questId);

            StandBeside(actor, boardA);
            boardSystem.CompleteQuestFromTerminal(actor, questId);
            Assert.That(quest.Closed, Is.False, "A board with only 2 of 3 items must not accept turn-in.");

            StandBeside(actor, boardB);
            boardSystem.CompleteQuestFromTerminal(actor, questId);
            Assert.That(quest.Closed, Is.False, "The other board must not accept the split items either.");
            Assert.That(RewardStacks().Except(rewardsBefore), Is.Empty, "No reward before a valid turn-in.");
        });

        await server.WaitAssertion(() =>
        {
            // Move all three items onto one board; only that board can complete the quest.
            transform.SetCoordinates(movedItem, entMan.GetComponent<TransformComponent>(palletA).Coordinates);
            StandBeside(actor, boardA);

            ui.OpenUi(pda, SWPdaUiKey.Key, actor);
            Assert.That(ui.TryGetUiState<SWPdaBoundUserInterfaceState>(pda, SWPdaUiKey.Key, out var pdaState), Is.True);
            Assert.That(pdaState!.Quests.First(q => q.Id == questId).Collected, Is.EqualTo(3));
            ui.CloseUi(pda, SWPdaUiKey.Key, actor);

            var rewardsBefore = RewardStacks();
            var quest = entMan.GetComponent<SWQuestBoardComponent>(boardA).Quests.First(q => q.Id == questId);
            boardSystem.CompleteQuestFromTerminal(actor, questId);
            Assert.That(quest.Closed, Is.True, "The board with all three items accepts the turn-in.");

            var spawned = RewardStacks().Except(rewardsBefore).ToList();
            Assert.That(spawned, Has.Count.EqualTo(1), "Exactly one reward stack must spawn.");
            Assert.That(entMan.GetComponent<StackComponent>(spawned[0]).Count, Is.EqualTo(quest.CashReward));

            boardSystem.CompleteQuestFromTerminal(actor, questId);
            Assert.That(RewardStacks().Except(rewardsBefore).Count(), Is.EqualTo(1),
                "Repeated turn-in must not mint a second reward.");
        });

        await pair.CleanReturnAsync();
    }
}

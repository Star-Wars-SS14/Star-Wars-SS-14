#nullable enable
using Content.Server._SW.Droids;
using Content.Shared._SW.Droids;
using Content.Shared._SW.TaskSystem;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._SW;

/// <summary>
/// Droids read the target's job from the ID card inside a PDA, not just from a card lying in the slot.
/// </summary>
[TestFixture]
public sealed class SWDroidLoyaltyTest
{
    [Test]
    public async Task DroidLoyaltyFindsJobThroughPdaCard()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var coords = map.GridCoords;
            var droid = entMan.SpawnEntity("SWMobDroidChassis", coords);
            var chassis = entMan.GetComponent<BorgChassisComponent>(droid);
            var chip = entMan.SpawnEntity("SWDroidLoyaltyChipRepublic", coords);
            Assert.That(server.System<SharedContainerSystem>().Insert(chip, chassis.ModuleContainer), Is.True);

            var itemSlots = server.System<ItemSlotsSystem>();
            var inventory = server.System<InventorySystem>();
            var loyalty = server.System<SWDroidLoyaltySystem>();

            EntityUid SpawnTarget()
            {
                var target = entMan.SpawnEntity("MobHuman", coords);
                return target;
            }

            void EquipPda(EntityUid target, string pdaProto, string? cardProto)
            {
                var pda = entMan.SpawnEntity(pdaProto, coords);
                if (cardProto != null)
                {
                    var card = entMan.SpawnEntity(cardProto, coords);
                    Assert.That(itemSlots.TryInsert(pda, PdaComponent.PdaIdSlotId, card, null), Is.True,
                        $"Could not insert {cardProto} into {pdaProto}.");
                }

                Assert.That(inventory.TryEquip(target, pda, "id", silent: true, force: true), Is.True,
                    $"Could not equip {pdaProto} in the id slot.");
            }

            var ownPda = SpawnTarget();
            EquipPda(ownPda, "SWPDAFactionRepublic", "SWIDCardRepublicSoldier");
            Assert.That(loyalty.IsTargetProtected(droid, ownPda), Is.True, "A Republic card inside a PDA protects.");

            var foreignPda = SpawnTarget();
            EquipPda(foreignPda, "SWPDAFactionRepublic", "SWIDCardEmpireSoldier");
            Assert.That(loyalty.IsTargetProtected(droid, foreignPda), Is.False, "A foreign card inside a Republic PDA does not protect.");

            var mixedPda = SpawnTarget();
            EquipPda(mixedPda, "SWPDAFactionEmpire", "SWIDCardRepublicSoldier");
            Assert.That(loyalty.IsTargetProtected(droid, mixedPda), Is.True, "The nested card decides, not the PDA chassis.");

            var standalone = SpawnTarget();
            var standaloneCard = entMan.SpawnEntity("SWIDCardRepublicSoldier", coords);
            Assert.That(inventory.TryEquip(standalone, standaloneCard, "id", silent: true, force: true), Is.True);
            Assert.That(loyalty.IsTargetProtected(droid, standalone), Is.True, "A standalone card in the id slot still works.");

            var emptyPda = SpawnTarget();
            EquipPda(emptyPda, "SWPDAFactionRepublic", null);
            var member = entMan.EnsureComponent<SWFactionMemberComponent>(emptyPda);
            member.Job = "SWRepublicSoldier";
            Assert.That(loyalty.IsTargetProtected(droid, emptyPda), Is.True, "An empty PDA falls back to the faction member job.");
        });

        await pair.CleanReturnAsync();
    }
}

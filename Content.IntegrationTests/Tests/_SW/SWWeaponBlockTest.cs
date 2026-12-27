#nullable enable
using System.Collections.Generic;
using Content.Client.Weapons.Melee;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._SW.ForceAbilities;
using Content.Shared._SW.ForceAbilities.SWMeleeWeaponSystem;
using Content.Shared.Damage;
using Content.Shared.Item;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Reflect;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._SW;

/// <summary>
/// Vibro weapons and the plasma sword can parry melee attacks, but they must not reflect shots.
/// </summary>
public sealed class SWWeaponBlockTest : InteractionTest
{
    [Test]
    [TestCase("SWVibroSword")]
    [TestCase("SWVibroDagger")]
    [TestCase("SWPlasmaSwordSyndicate")]
    public async Task ParriesMeleeWithoutReflectingShots(string prototype)
    {
        var weaponNet = await PlaceInHands(prototype);
        var weapon = ToServer(weaponNet);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.TryGetComponent<SWWeaponBlockComponent>(weapon, out var block), Is.True);
            Assert.That(block!.BlocksMelee, Is.True);
            Assert.That(block.BlocksProjectiles, Is.False);
            Assert.That(block.RequiresForceUser, Is.False);
            Assert.That(block.RequiresActivation, Is.EqualTo(prototype.StartsWith("SWVibro")));

            if (prototype.StartsWith("SWVibro"))
            {
                Assert.That(SEntMan.HasComponent<ReflectComponent>(weapon), Is.False,
                    "Vibro weapons must not have a Reflect component.");
            }
            else
            {
                Assert.That(SEntMan.TryGetComponent<ReflectComponent>(weapon, out var reflect), Is.True);
                Assert.That(reflect!.ReflectProb, Is.Zero, "The plasma sword must not reflect shots while idle.");
            }
        });

        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new SWTryReflectEvent(weaponNet)));
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            var block = SEntMan.GetComponent<SWWeaponBlockComponent>(weapon);
            Assert.That(block.IsBlocking, Is.True, "The weapon did not raise its block.");

            if (SEntMan.TryGetComponent<ReflectComponent>(weapon, out var reflect))
                Assert.That(reflect.ReflectProb, Is.Zero, "Raising the block must not enable shot reflection.");
        });

        var handled = false;
        await Server.WaitPost(() =>
        {
            var hit = new MeleeHitEvent(new HashSet<EntityUid> { SPlayer }, SPlayer, weapon, new DamageSpecifier(), null);
            SEntMan.EventBus.RaiseLocalEvent(weapon, hit);
            handled = hit.Handled;
        });
        await RunTicks(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(handled, Is.True, "The raised block did not parry a melee hit.");

            var block = SEntMan.GetComponent<SWWeaponBlockComponent>(weapon);
            Assert.That(block.IsBlocking, Is.False, "Parrying a melee hit must lower the block.");

            if (SEntMan.TryGetComponent<ReflectComponent>(weapon, out var reflect))
                Assert.That(reflect.ReflectProb, Is.Zero, "Parrying must not enable shot reflection.");
        });
    }

    [Test]
    [TestCase("SWVibroSword")]
    [TestCase("SWVibroDagger")]
    public async Task BlockInputsAreIgnoredWhileVibroWeaponIsInactive(string prototype)
    {
        var weaponNet = await PlaceInHands(prototype, enableToggleable: false);
        var weapon = ToServer(weaponNet);
        await RunTicks(5);
        var clientWeapon = ToClient(weaponNet);
        var melee = Client.System<MeleeWeaponSystem>();

        await Client.WaitAssertion(() =>
        {
            Assert.That(melee.CanUseSWWeaponBlock(CPlayer, clientWeapon), Is.False,
                "An inactive vibro weapon must not intercept attack or block buttons.");
        });

        await Server.WaitAssertion(() => Assert.That(ItemToggleSys.TrySetActive(weapon, true), Is.True));
        await RunTicks(5);

        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.EntityExists(clientWeapon), Is.True, "Client weapon entity does not exist.");
            Assert.That(CEntMan.HasComponent<ItemComponent>(clientWeapon), Is.True, "Client weapon has no ItemComponent.");
            Assert.That(CEntMan.TryGetComponent<SWWeaponBlockComponent>(clientWeapon, out var clientBlock), Is.True,
                "Client weapon has no SWWeaponBlockComponent.");
            Assert.That(clientBlock!.RequiresForceUser, Is.False, "Client did not receive RequiresForceUser.");
            Assert.That(clientBlock.RequiresActivation, Is.True, "Client did not receive RequiresActivation.");
            Assert.That(CEntMan.TryGetComponent<ItemToggleComponent>(clientWeapon, out var toggle), Is.True);
            Assert.That(toggle!.Activated, Is.True, "Client did not receive activated ItemToggle state.");
            Assert.That(melee.CanUseSWWeaponBlock(CPlayer, clientWeapon), Is.True,
                "An active vibro weapon must intercept attack and block buttons.");
        });

        await Server.WaitAssertion(() => Assert.That(ItemToggleSys.TrySetActive(weapon, false), Is.True));
        await RunTicks(5);

        await Client.WaitAssertion(() =>
        {
            Assert.That(melee.CanUseSWWeaponBlock(CPlayer, clientWeapon), Is.False,
                "A deactivated vibro weapon must stop intercepting attack or block buttons.");
        });
    }

    [Test]
    [TestCase("SWVibroSword")]
    [TestCase("SWVibroDagger")]
    public async Task DeactivatingWeaponDropsActiveBlockAndStartsCooldown(string prototype)
    {
        var weaponNet = await PlaceInHands(prototype);
        var weapon = ToServer(weaponNet);

        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new SWTryReflectEvent(weaponNet)));
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<SWWeaponBlockComponent>(weapon).IsBlocking, Is.True,
                "The weapon did not raise its block.");
            Assert.That(ItemToggleSys.TrySetActive(weapon, false), Is.True);
            Assert.That(SEntMan.GetComponent<SWWeaponBlockComponent>(weapon).IsBlocking, Is.False,
                "Deactivating the weapon must lower its active block.");
        });
        await RunTicks(3);

        var handled = false;
        await Server.WaitPost(() =>
        {
            var hit = new MeleeHitEvent(new HashSet<EntityUid> { SPlayer }, SPlayer, weapon, new DamageSpecifier(), null);
            SEntMan.EventBus.RaiseLocalEvent(weapon, hit);
            handled = hit.Handled;
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(handled, Is.False, "A deactivated weapon must not parry melee hits.");
        });

        await Server.WaitAssertion(() => Assert.That(ItemToggleSys.TrySetActive(weapon, true), Is.True));
        await RunTicks(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<SWWeaponBlockComponent>(weapon).IsBlocking, Is.False,
                "Reactivating the weapon must not restore its old block.");
        });

        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new SWTryReflectEvent(weaponNet)));
        await RunTicks(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<SWWeaponBlockComponent>(weapon).IsBlocking, Is.False,
                "The block cooldown after deactivation must be preserved.");
        });

        await RunSeconds(1f);
        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new SWTryReflectEvent(weaponNet)));
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<SWWeaponBlockComponent>(weapon).IsBlocking, Is.True,
                "The weapon must be able to raise its block again after the cooldown.");
        });
    }
}

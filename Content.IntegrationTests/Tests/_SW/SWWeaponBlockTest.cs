#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._SW.ForceAbilities;
using Content.Shared._SW.ForceAbilities.SWMeleeWeaponSystem;
using Content.Shared.Damage;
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
}

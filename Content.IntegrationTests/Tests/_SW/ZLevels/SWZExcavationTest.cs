using System.Numerics;
using Content.Server._SW.ZLevels;
using Content.Shared._SW.ZLevels;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._SW.ZLevels;

[TestFixture]
public sealed class SWZExcavationTest
{
    [Test]
    public async Task TwoShaftsShareTheSameUndergroundAndSealIndependently()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var definition = server.ResolveDependency<IPrototypeManager>().Index<SWZStackPrototype>("SWZBalmorraDemo");
            var stacks = server.System<SWZStackSystem>();
            var topology = server.System<MapLayerSystem>();
            var excavation = server.System<SWZExcavationSystem>();
            var maps = server.System<SharedMapSystem>();
            var shafts = server.System<SWZShaftSystem>();
            var transform = server.System<SharedTransformSystem>();
            var entities = server.EntMan;

            Assert.That(stacks.TryLoad(definition, out var root), Is.True);
            var a = new MapCoordinates(new Vector2(3.5f, 4.5f), root);
            var b = new MapCoordinates(new Vector2(7.5f, 4.5f), root);
            Assert.That(topology.TryOffsetLayer(a, -1, out var lowerA), Is.True);
            Assert.That(topology.TryOffsetLayer(b, -1, out var lowerB), Is.True);
            Assert.That(lowerA.MapId, Is.EqualTo(lowerB.MapId));
            Assert.That(lowerA.Position, Is.EqualTo(a.Position));
            try
            {
                Assert.That(excavation.TryChangeBoundary(a, SWZDigAction.Open), Is.True);
                Assert.That(excavation.TryChangeBoundary(a, SWZDigAction.Open), Is.False);
                Assert.That(excavation.TryChangeBoundary(b, SWZDigAction.Open), Is.True);

                Assert.That(shafts.TryGetCell(a, out var highGrid, out var highTile), Is.True);
                Assert.That(shafts.TryGetCell(lowerA, out var lowGrid, out var lowTile), Is.True);
                var topEnd = shafts.FindEnd(highGrid, highTile, -1)!.Value;
                var bottomEnd = shafts.FindEnd(lowGrid, lowTile, 1)!.Value;
                var user = entities.SpawnEntity("MobHuman", new EntityCoordinates(highGrid.Owner, 2.5f, 4.5f));
                Assert.That(shafts.TryClimb(user,
                    (topEnd, entities.GetComponent<SWZShaftEndComponent>(topEnd))), Is.True);
                Assert.That(transform.GetMapCoordinates(user), Is.EqualTo(lowerA));
                Assert.That(excavation.TryChangeBoundary(a, SWZDigAction.Seal), Is.False,
                    "A shaft cannot be sealed with a person in the lower entrance.");
                Assert.That(shafts.TryClimb(user,
                    (bottomEnd, entities.GetComponent<SWZShaftEndComponent>(bottomEnd))), Is.True);
                Assert.That(transform.GetMapCoordinates(user), Is.EqualTo(a));
                transform.SetMapCoordinates(user, new MapCoordinates(a.Position + new Vector2(-1, 0), root));

                Assert.That(excavation.TryChangeBoundary(a, SWZDigAction.Seal), Is.True);
                Assert.That(excavation.TryChangeBoundary(a, SWZDigAction.Seal), Is.False);
                Assert.That(excavation.TryChangeBoundary(b, SWZDigAction.Open), Is.False,
                    "Sealing the other shaft must not reset this opening.");

                Assert.That(excavation.TryChangeBoundary(lowerA, SWZDigAction.Open), Is.True,
                    "A player below can re-open the sealed boundary.");
                Assert.That(excavation.TryChangeBoundary(lowerA, SWZDigAction.Seal), Is.False,
                    "Sealing is intentionally surface-only.");
                Assert.That(excavation.TryChangeBoundary(b, SWZDigAction.Seal), Is.True);

                Assert.That(excavation.TryChangeBoundary(new MapCoordinates(new Vector2(30, 30), root), SWZDigAction.Open),
                    Is.False, "The edge of the grid must not be treated as excavatable ground.");
            }
            finally
            {
                maps.DeleteMap(lowerA.MapId);
                maps.DeleteMap(root);
            }
        });

        await pair.CleanReturnAsync();
    }
}

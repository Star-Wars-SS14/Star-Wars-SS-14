using System.Numerics;
using System.Linq;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos;
using Content.Server._SW.ZLevels;
using Content.Server.GameTicking;
using Content.Shared._SW.ZLevels;
using Content.Shared.Maps;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._SW.ZLevels;

[TestFixture]
public sealed class SWZOldBalmorraMineTest
{
    [Test]
    public async Task OldBalmorraLoadsBothShaftsAndKeepsItsSurfaceTerrainOnBackfill()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, ServerSeed = 1264410990 });
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var prototypes = server.ResolveDependency<IPrototypeManager>();
            var ticker = server.System<GameTicker>();
            var layers = server.System<MapLayerSystem>();
            var maps = server.System<SharedMapSystem>();
            var shafts = server.System<SWZShaftSystem>();
            var excavation = server.System<SWZExcavationSystem>();
            var tiles = server.ResolveDependency<ITileDefinitionManager>();
            var entities = server.EntMan;
            var transform = server.System<SharedTransformSystem>();

            ticker.LoadGameMap(prototypes.Index<GameMapPrototype>("oldBalmora"), out var surface);
            Assert.That(entities.HasComponent<SWZRiftComponent>(maps.GetMap(surface)), Is.True);
            var a = new MapCoordinates(new Vector2(67f, -183f), surface);
            var b = new MapCoordinates(new Vector2(71f, -179f), surface);
            Assert.That(layers.TryOffsetLayer(a, -1, out var lowerA), Is.True);
            Assert.That(layers.TryOffsetLayer(b, -1, out var lowerB), Is.True);
            Assert.That(lowerA.MapId, Is.EqualTo(lowerB.MapId));
            // Match normal round startup, not the paused map-deserialization phase.
            if (!maps.IsInitialized(surface))
                maps.InitializeMap(surface);

            Assert.That(shafts.TryGetCell(a, out var topGrid, out var topIndex), Is.True);
            Assert.That(shafts.TryGetCell(lowerA, out var lowGrid, out var lowIndex), Is.True);
            Assert.That(shafts.TryGetCell(b, out var topGridB, out var topIndexB), Is.True);
            Assert.That(shafts.TryGetCell(lowerB, out var lowGridB, out var lowIndexB), Is.True);
            var entry = shafts.FindEnd(topGrid, topIndex, -1)!.Value;
            var exit = shafts.FindEnd(lowGridB, lowIndexB, 1)!.Value;
            Assert.That(shafts.FindEnd(lowGrid, lowIndex, 1), Is.Not.Null);
            Assert.That(shafts.FindEnd(topGridB, topIndexB, -1), Is.Not.Null);

            var user = entities.SpawnEntity("MobHuman", transform.ToCoordinates(a));
            Assert.That(shafts.TryClimb(user, (entry, entities.GetComponent<SWZShaftEndComponent>(entry))), Is.True);
            Assert.That(transform.GetMapCoordinates(user), Is.EqualTo(lowerA));
            var air = server.System<AtmosphereSystem>().GetTileMixture(user);
            Assert.That(air?.GetMoles(Gas.Oxygen), Is.GreaterThan(0f), "The enclosed mine must be breathable.");
            Assert.That(excavation.TryChangeBoundary(a, SWZDigAction.Seal), Is.False);
            transform.SetMapCoordinates(user, lowerB);
            Assert.That(shafts.TryClimb(user, (exit, entities.GetComponent<SWZShaftEndComponent>(exit))), Is.True);
            Assert.That(transform.GetMapCoordinates(user), Is.EqualTo(b));
            var inside = entities.SpawnEntity("MobHuman", transform.ToCoordinates(
                new MapCoordinates(new Vector2(73f, -179f), lowerA.MapId)));
            Assert.That(server.System<SWZRiftSystem>().GetVisible(user), Does.Contain(inside),
                "From the upper end of the far shaft, a miner inside the real opening is visible.");


            Assert.That(excavation.TryChangeBoundary(a, SWZDigAction.Seal), Is.True);
            Assert.That(maps.GetTileRef(topGrid, topIndex).Tile.TypeId, Is.EqualTo(tiles["FloorCaveDrought"].TileId));
            Assert.That(excavation.TryChangeBoundary(lowerA, SWZDigAction.Open), Is.True);
            Assert.That(shafts.FindEnd(topGridB, topIndexB, -1), Is.Not.Null);
            var passage = server.System<SWZPassageSystem>();
            var ladder = entities.EntityQuery<SWZPassageEndComponent, TransformComponent>().Single(comp =>
                comp.Item2.MapID == surface && comp.Item1.Kind == SWZPassageKind.Ladder);
            var stairs = entities.EntityQuery<SWZPassageEndComponent, TransformComponent>().Single(comp =>
                comp.Item2.MapID == surface && comp.Item1.Kind == SWZPassageKind.Stairs);
            var ladderAt = transform.GetMapCoordinates(ladder.Item2.Owner);
            transform.SetMapCoordinates(user, ladderAt);
            Assert.That(excavation.TryChangeBoundary(ladderAt, SWZDigAction.Open), Is.False);
            Assert.That(passage.TryTraverse(user, (ladder.Item2.Owner, ladder.Item1)), Is.True);
            Assert.That(transform.GetMapCoordinates(user), Is.EqualTo(new MapCoordinates(new(69, -183), lowerA.MapId)));

            transform.SetMapCoordinates(user, transform.GetMapCoordinates(stairs.Item2.Owner));
            Assert.That(passage.TryTraverse(user, (stairs.Item2.Owner, stairs.Item1)), Is.True);
            Assert.That(transform.GetMapCoordinates(user), Is.EqualTo(new MapCoordinates(new(71, -180), lowerA.MapId)));

            Assert.That(excavation.TryChangeBoundary(new MapCoordinates(new Vector2(0, 0), surface), SWZDigAction.Open),
                Is.False, "The mine must not make arbitrary surface terrain diggable.");
        });

        await pair.CleanReturnAsync();
    }
}

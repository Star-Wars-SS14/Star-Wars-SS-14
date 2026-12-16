using System.Linq;
using System.Numerics;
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
    public async Task OldBalmorraLoadsWithoutZStackOrGeneratedEntrances()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, ServerSeed = 1264410990 });
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var ticker = server.System<ServerGameTicker>();
            var maps = server.System<SharedMapSystem>();
            var layers = server.System<MapLayerSystem>();
            ticker.LoadGameMap(server.ResolveDependency<IPrototypeManager>().Index<GameMapPrototype>("oldBalmora"), out var surface);
            Assert.That(maps.MapExists(surface), Is.True);
            Assert.That(server.System<SharedMapSystem>().GetAllGrids(surface), Is.Not.Empty);
            var surfaceUid = maps.GetMap(surface);
            Assert.That(em.HasComponent<SWZRiftComponent>(surfaceUid), Is.False);
            Assert.That(em.HasComponent<SWZLayerNavigationComponent>(surfaceUid), Is.False);
            Assert.That(layers.TryOffsetLayer(new MapCoordinates(Vector2.Zero, surface), -1, out _), Is.False);
            Assert.That(em.EntityQuery<SWZShaftEndComponent, TransformComponent>(includePaused: true)
                .Any(pair => pair.Item2.MapID == surface), Is.False);
            Assert.That(em.EntityQuery<SWZPassageEndComponent, TransformComponent>(includePaused: true)
                .Any(pair => pair.Item2.MapID == surface), Is.False);
        });
        await pair.CleanReturnAsync();
    }
}

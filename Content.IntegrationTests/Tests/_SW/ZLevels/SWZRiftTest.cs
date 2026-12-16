using System.Linq;
using System.Numerics;
using Content.Server._SW.ZLevels;
using Content.Shared._SW.ZLevels;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._SW.ZLevels;

[TestFixture]
public sealed class SWZRiftTest
{
    [Test]
    public async Task StreamsMovingActorOnlyThroughTheOpening()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, Connected = true, DisableInterpolate = true });
        var (server, client) = pair;
        var em = server.EntMan;
        var transform = server.System<SharedTransformSystem>();
        var maps = server.System<SharedMapSystem>();
        var players = server.ResolveDependency<ISharedPlayerManager>();
        var layers = server.System<MapLayerSystem>();
        var rifts = server.System<SWZRiftSystem>();

        var surface = MapId.Nullspace;
        var below = MapId.Nullspace;
        EntityUid observer = default;
        EntityUid runner = default;
        EntityUid hidden = default;
        NetEntity runnerNet = default;
        NetEntity hiddenNet = default;
        NetEntity surfaceNet = default;
        var middle = new Vector2(4.5f, 2.5f);
        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(CVars.NetPVS, true);
            var map = maps.CreateMap(out surface);
            maps.CreateMap(out below);
            var surfaceGrid = server.System<SharedMapSystem>().CreateGridEntity(surface);
            var lowerGrid = server.System<SharedMapSystem>().CreateGridEntity(below);
            var floor = new Tile(server.ResolveDependency<ITileDefinitionManager>()["FloorCave"].TileId);
            var opening = new Box2(3, 2, 7, 5);
            for (var y = 0; y < 7; y++)
            for (var x = 0; x < 10; x++)
            {
                var cell = new Vector2i(x, y);
                maps.SetTile(surfaceGrid, cell, floor);
                maps.SetTile(lowerGrid, cell, floor);
                if (opening.Contains(new Vector2(x + 0.5f, y + 0.5f)))
                    em.SpawnEntity("CMWallRock", maps.GridTileToLocal(surfaceGrid.Owner, surfaceGrid.Comp, cell));
            }

            Assert.That(layers.TryAddLayer(surface, -1, below), Is.True);
            Assert.That(rifts.TryOpen(surface, opening, Vector2.Zero, "CMWallRock", "SWZRiftRailing"), Is.True);
            surfaceNet = em.GetNetEntity(map);
            Assert.That(em.HasComponent<SWZRiftComponent>(map), Is.True);
            for (var y = 2; y < 5; y++)
            for (var x = 3; x < 7; x++)
                Assert.That(maps.GetTileRef(surfaceGrid, new Vector2i(x, y)).Tile.IsEmpty, Is.True);

            var target = new MapCoordinates(middle, below);
            observer = em.SpawnEntity("MobHuman", transform.ToCoordinates(new MapCoordinates(new(2.5f, 2.5f), surface)));
            runner = em.SpawnEntity("MobHuman", transform.ToCoordinates(target));
            hidden = em.SpawnEntity("MobHuman", transform.ToCoordinates(new MapCoordinates(new(1.5f, 1.5f), below)));
            runnerNet = em.GetNetEntity(runner);
            hiddenNet = em.GetNetEntity(hidden);
            Assert.That(rifts.GetVisible(observer), Does.Contain(runner));
            Assert.That(rifts.GetVisible(observer), Does.Not.Contain(hidden));
            Assert.That(rifts.GetVisible(runner), Is.Null, "The sightline does not go back up.");
            Assert.That(players.SetAttachedEntity(players.Sessions.Single(), observer), Is.True);
        });

        await pair.RunTicksSync(16);
        await client.WaitAssertion(() =>
        {
            Assert.That(client.EntMan.TryGetEntity(surfaceNet, out var clientSurface), Is.True);
            Assert.That(client.EntMan.HasComponent<SWZRiftComponent>(clientSurface!.Value), Is.True);
            Assert.That(client.EntMan.TryGetEntity(runnerNet, out _), Is.True, "PVS must stream the actual actor, not a stand-in.");
            Assert.That(client.EntMan.TryGetEntity(hiddenNet, out _), Is.False);
        });

        var next = new Vector2(5.5f, 2.5f);
        await server.WaitPost(() => transform.SetMapCoordinates(runner, new MapCoordinates(next, below)));
        await pair.RunTicksSync(12);
        await client.WaitAssertion(() =>
        {
            var clientRunner = client.EntMan.GetEntity(runnerNet);
            Assert.That(client.System<SharedTransformSystem>().GetWorldPosition(clientRunner), Is.EqualTo(next));
        });

        // Walking out of the aperture or away from the rim must revoke real entity streaming.
        await server.WaitPost(() => transform.SetMapCoordinates(runner, new MapCoordinates(new(1.75f, 3.5f), below)));
        await pair.RunTicksSync(16);
        await client.WaitAssertion(() =>
        {
            if (client.EntMan.TryGetEntity(runnerNet, out var detached))
                Assert.That(client.MetaData(detached.Value).Flags.HasFlag(MetaDataFlags.Detached), Is.True);
        });

        await pair.CleanReturnAsync();
    }
}

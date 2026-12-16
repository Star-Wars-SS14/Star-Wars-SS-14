using System.Linq;
using System.Numerics;
using Content.Server._SW.ZLevels;
using Content.Shared._SW.ZLevels;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._SW.ZLevels;

[TestFixture]
public sealed class SWZPassageTest
{

    [Test]
    public async Task WalkingOntoStairsTransfersOnlyOnceAndRequiresAReciprocalEndpoint()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var transform = server.System<SharedTransformSystem>();
        var physics = server.System<SharedPhysicsSystem>();
        var stacks = server.System<SWZStackSystem>();
        var layers = server.System<MapLayerSystem>();
        var passages = server.System<SWZPassageSystem>();
        var xy = new Vector2(7.5f, 4.5f);

        EntityUid walker = default;
        EntityUid stairsUp = default;
        MapCoordinates destination = default;
        MapId root = MapId.Nullspace;
        await server.WaitAssertion(() =>
        {
            using var fixture = SWZTestStack.Create(server);
            Assert.That(stacks.TryLoad(fixture.Definition, out root), Is.True);
            var top = new MapCoordinates(xy, root);
            var start = new MapCoordinates(xy - new Vector2(0, 0.32f), root);
            Assert.That(layers.TryOffsetLayer(top, -1, out var low), Is.True);
            destination = new MapCoordinates(low.Position + Vector2.UnitY, low.MapId);
            var upperGrid = server.System<SharedMapSystem>().GetAllGrids(root).Single();
            var lowerGrid = server.System<SharedMapSystem>().GetAllGrids(low.MapId).Single();
            // These fixture grids are authored at the common world origin.
            var stairsDown = em.SpawnEntity("SWZStairsDown", new EntityCoordinates(upperGrid.Owner, top.Position));
            stairsUp = em.SpawnEntity("SWZStairsUp", new EntityCoordinates(lowerGrid.Owner, destination.Position));
            walker = em.SpawnEntity("MobHuman", new EntityCoordinates(upperGrid.Owner, start.Position));

            var downComp = em.GetComponent<SWZPassageEndComponent>(stairsDown);
            var upComp = em.GetComponent<SWZPassageEndComponent>(stairsUp);
            Assert.That(passages.TryTraverse(walker, (stairsDown, downComp)), Is.False, "Both offsets must point to one another.");
            transform.SetLocalRotation(stairsUp, Angle.FromDegrees(180));

            var blocker = em.SpawnEntity("MobHuman", new EntityCoordinates(lowerGrid.Owner, destination.Position));
            Assert.That(passages.TryTraverse(walker, (stairsDown, downComp)), Is.False, "Never land inside another player.");
            em.DeleteEntity(blocker);
            physics.SetLinearVelocity(walker, new Vector2(0, 2.5f));
        });

        await server.WaitRunTicks(16);
        await server.WaitAssertion(() =>
        {
            Assert.That(transform.GetMapCoordinates(walker), Is.EqualTo(destination),
                "The actual step trigger must move the character, with no bounce back.");
            Assert.That(passages.TryTraverse(walker, (stairsUp, em.GetComponent<SWZPassageEndComponent>(stairsUp))), Is.False);
            transform.SetMapCoordinates(walker, new MapCoordinates(destination.Position + Vector2.UnitX, destination.MapId));
        });

        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            transform.SetMapCoordinates(walker, new MapCoordinates(destination.Position + new Vector2(0, 0.3f), destination.MapId));
            Assert.That(passages.TryTraverse(walker, (stairsUp, em.GetComponent<SWZPassageEndComponent>(stairsUp))), Is.True);
            Assert.That(transform.GetMapCoordinates(walker), Is.EqualTo(new MapCoordinates(xy, root)));
        });
        await pair.CleanReturnAsync();
    }
}

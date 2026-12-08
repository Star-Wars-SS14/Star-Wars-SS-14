using System.Linq;
using System.Numerics;
using Content.Client._SW.ZLevels;
using Content.Server._SW.ZLevels;
using Content.Shared._SW.ZLevels;
using Content.Shared.Ghost;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._SW.ZLevels;

[TestFixture]
public sealed class SWZLayerNavigationTest
{
    private static readonly ProtoId<SWZStackPrototype> Demo = "SWZBalmorraDemo";

    [Test]
    public async Task SpectatorButtonsChangeLayersAtSameXYAndRejectLivingActors()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, Connected = true });
        var (server, client) = pair;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var transform = server.System<SharedTransformSystem>();
        var nav = server.System<SWZLayerNavigationSystem>();
        var ghostSystem = server.System<SharedGhostSystem>();
        var pm = server.ResolveDependency<ISharedPlayerManager>();
        var cNav = client.System<SWZLayerClientSystem>();

        var surface = MapId.Nullspace;
        var below = MapId.Nullspace;
        EntityUid observer = default;
        var xy = new Vector2(3.5f, 4.5f);
        await server.WaitAssertion(() =>
        {
            var definition = server.ResolveDependency<IPrototypeManager>().Index(Demo);
            Assert.That(server.System<SWZStackSystem>().TryLoad(definition, out surface), Is.True);
            var start = new MapCoordinates(xy, surface);
            Assert.That(server.System<MapLayerSystem>().TryOffsetLayer(start, -1, out var lower), Is.True);
            below = lower.MapId;
            var map = maps.GetMap(surface);
            var p = transform.ToCoordinates(start);
            var living = em.SpawnEntity("MobHuman", p);
            observer = em.SpawnEntity("MobObserver", p);

            Assert.That(nav.TrySwitch(living, map, -1, canMap: true), Is.False);
            ghostSystem.SetCanReturnToBody(observer, true);
            Assert.That(nav.TrySwitch(observer, map, -1, canMap: false), Is.False);
            ghostSystem.SetCanReturnToBody(observer, false);
            Assert.That(nav.TrySwitch(observer, map, -7, canMap: false), Is.False);
            Assert.That(nav.TrySwitch(observer, maps.GetMap(below), -1, canMap: false), Is.False);
            Assert.That(nav.TrySwitch(observer, map, 1, canMap: false), Is.False);
            Assert.That(pm.SetAttachedEntity(pm.Sessions.Single(), observer), Is.True);
        });

        await pair.RunTicksSync(12);
        await client.WaitAssertion(() =>
        {
            Assert.That(cNav.TryGetLayer(false, out var layer), Is.True);
            Assert.That(layer.Comp.Level, Is.Zero);
            Assert.That(layer.Comp.HasBelow, Is.True);
            Assert.That(layer.Comp.HasAbove, Is.False);
            cNav.Switch(false, -1);
        });
        await pair.RunTicksSync(12);
        await server.WaitAssertion(() => Assert.That(transform.GetMapCoordinates(observer),
            Is.EqualTo(new MapCoordinates(xy, below))));

        await client.WaitAssertion(() =>
        {
            Assert.That(cNav.TryGetLayer(false, out var layer), Is.True);
            Assert.That(layer.Comp.Level, Is.EqualTo(-1));
            Assert.That(layer.Comp.HasAbove, Is.True);
            Assert.That(layer.Comp.HasBelow, Is.False);
            cNav.Switch(false, 1);
        });
        await pair.RunTicksSync(12);
        await server.WaitAssertion(() => Assert.That(transform.GetMapCoordinates(observer),
            Is.EqualTo(new MapCoordinates(xy, surface))));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AuthoringCopiesArePausedAndOnlyMappingObserversCanSwitch()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var layers = server.System<MapLayerSystem>();
        var nav = server.System<SWZLayerNavigationSystem>();
        var transform = server.System<SharedTransformSystem>();

        await server.WaitAssertion(() =>
        {
            var definition = server.ResolveDependency<IPrototypeManager>().Index(Demo);
            var system = server.System<SWZAuthoringSystem>();
            Assert.That(system.TryLoad(definition, out var entry), Is.True);
            Assert.That(system.TryLoad(definition, out var separate), Is.True);
            Assert.That(separate.MapId, Is.Not.EqualTo(entry.MapId));
            Assert.That(layers.TryOffsetLayer(entry, -1, out var lower), Is.True);
            Assert.That(maps.IsPaused(entry.MapId), Is.True);
            Assert.That(maps.IsPaused(lower.MapId), Is.True);
            Assert.That(maps.IsInitialized(entry.MapId), Is.False);
            var mapUid = maps.GetMap(entry.MapId);
            var meta = em.GetComponent<SWZLayerNavigationComponent>(mapUid);
            Assert.That(meta.Editing && meta.HasBelow && !meta.HasAbove, Is.True);
            Assert.That(em.HasComponent<SWZRiftComponent>(mapUid), Is.False);

            var mapper = em.SpawnEntity("AdminObserver", transform.ToCoordinates(entry));
            var ghost = em.SpawnEntity("MobObserver", transform.ToCoordinates(entry));
            Assert.That(nav.TrySwitch(ghost, mapUid, -1, canMap: true), Is.False);
            Assert.That(nav.TrySwitch(mapper, mapUid, -1, canMap: false), Is.False);
            Assert.That(nav.TrySwitch(mapper, mapUid, -1, canMap: true), Is.True);
            Assert.That(transform.GetMapCoordinates(mapper), Is.EqualTo(lower));
            Assert.That(nav.TrySwitch(mapper, maps.GetMap(lower.MapId), 1, canMap: true), Is.True);
            Assert.That(transform.GetMapCoordinates(mapper), Is.EqualTo(entry));
        });
        await pair.CleanReturnAsync();
    }
}

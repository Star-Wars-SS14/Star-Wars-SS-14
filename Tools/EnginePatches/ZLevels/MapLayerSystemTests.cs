using System.Numerics;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.UnitTesting.Server;

namespace Robust.UnitTesting.Shared.Map;

[TestFixture, TestOf(typeof(MapLayerSystem))]
public sealed class MapLayerSystemTests
{
    private static ISimulation CreateSimulation() =>
        RobustServerSimulation.NewSimulation()
            .RegisterEntitySystems(manager => manager.LoadExtraSystemType<MapLayerSystem>())
            .InitializeInstance();

    [Test]
    public void StandaloneMapIsLevelZero()
    {
        var sim = CreateSimulation();
        var layers = sim.Resolve<IEntityManager>().System<MapLayerSystem>();
        var map = sim.CreateMap().MapId;
        var source = new MapCoordinates(Vector2.One, map);

        Assert.That(layers.TryGetLayer(map, out var root, out var level), Is.True);
        Assert.That(root, Is.EqualTo(map));
        Assert.That(level, Is.Zero);
        Assert.That(layers.TryOffsetLayer(source, 0, out var same), Is.True);
        Assert.That(same, Is.EqualTo(source));
        Assert.That(layers.TryOffsetLayer(source, -1, out _), Is.False);
        Assert.That(layers.TryGetLayer(MapId.Nullspace, out _, out _), Is.False);
    }

    [Test]
    public void StackResolvesBothDirectionsWithoutChangingXY()
    {
        var sim = CreateSimulation();
        var layers = sim.Resolve<IEntityManager>().System<MapLayerSystem>();
        var map = sim.CreateMap().MapId;
        var below = sim.CreateMap().MapId;
        var unrelated = sim.CreateMap().MapId;
        var source = new MapCoordinates(new Vector2(-4.5f, 7.25f), map);

        Assert.That(layers.TryAddLayer(map, -1, below), Is.True);
        Assert.That(layers.TryOffsetLayer(source, -1, out var underground), Is.True);
        Assert.That(underground, Is.EqualTo(new MapCoordinates(source.Position, below)));
        Assert.That(layers.TryOffsetLayer(underground, 1, out var surface), Is.True);
        Assert.That(surface, Is.EqualTo(source));
        Assert.That(layers.TryOffsetLayer(underground, -1, out _), Is.False);
        Assert.That(layers.TryOffsetLayer(new MapCoordinates(source.Position, unrelated), -1, out _), Is.False);
    }

    [Test]
    public void RegistrationRejectsOverlappingMembershipAndLevels()
    {
        var sim = CreateSimulation();
        var layers = sim.Resolve<IEntityManager>().System<MapLayerSystem>();
        var root = sim.CreateMap().MapId;
        var first = sim.CreateMap().MapId;
        var second = sim.CreateMap().MapId;

        Assert.That(layers.TryAddLayer(root, -1, first), Is.True);
        Assert.That(layers.TryAddLayer(root, -1, second), Is.False);
        Assert.That(layers.TryAddLayer(second, -1, first), Is.False);
        Assert.That(layers.TryAddLayer(first, -1, second), Is.False);
        Assert.That(layers.TryAddLayer(root, 0, second), Is.False);
        Assert.That(layers.TryAddLayer(root, 1, root), Is.False);
        Assert.That(layers.TryAddLayer(root, 1, MapId.Nullspace), Is.False);
        Assert.That(layers.TryAddLayer(root, 1, second), Is.True);
    }

    [Test]
    public void DeletingMemberOrRootClearsTopology()
    {
        var sim = CreateSimulation();
        var entityManager = sim.Resolve<IEntityManager>();
        var layers = entityManager.System<MapLayerSystem>();
        var maps = entityManager.System<SharedMapSystem>();
        var root = sim.CreateMap().MapId;
        var first = sim.CreateMap().MapId;
        var second = sim.CreateMap().MapId;

        Assert.That(layers.TryAddLayer(root, -1, first), Is.True);
        maps.DeleteMap(first);
        Assert.That(layers.TryOffsetLayer(new MapCoordinates(Vector2.Zero, root), -1, out _), Is.False);
        Assert.That(layers.TryAddLayer(root, -1, second), Is.True);

        maps.DeleteMap(root);
        Assert.That(layers.TryGetLayer(second, out var newRoot, out var level), Is.True);
        Assert.That(newRoot, Is.EqualTo(second));
        Assert.That(level, Is.Zero);
        Assert.That(layers.TryGetLayer(root, out _, out _), Is.False);
    }
}

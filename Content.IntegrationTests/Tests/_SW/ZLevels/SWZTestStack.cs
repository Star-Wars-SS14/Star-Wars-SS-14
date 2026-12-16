using System;
using Content.Shared._SW.ZLevels;
using Content.Shared.Gravity;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Utility;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._SW.ZLevels;

/// <summary>Creates isolated map inputs for stack tests without shipping test maps as game resources.</summary>
internal sealed class SWZTestStack : IDisposable
{
    private readonly IResourceManager _resources;
    private readonly ResPath _surface;
    private readonly ResPath _lower;
    public SWZStackPrototype Definition { get; }

    private SWZTestStack(IResourceManager resources, ResPath surface, ResPath lower)
    {
        _resources = resources;
        _surface = surface;
        _lower = lower;
        Definition = new SWZStackPrototype { Levels = new() { [0] = surface, [-1] = lower }, Excavation = true };
    }

    public static SWZTestStack Create(RobustIntegrationTest.ServerIntegrationInstance server)
    {
        var resources = server.ResolveDependency<IResourceManager>();
        var id = Guid.NewGuid();
        var fixture = new SWZTestStack(resources, new ResPath($"/swz-test-{id}-surface.yml"), new ResPath($"/swz-test-{id}-lower.yml"));
        try
        {
            SaveMap(server, fixture._surface);
            SaveMap(server, fixture._lower);
            return fixture;
        }
        catch
        {
            fixture.Dispose();
            throw;
        }
    }

    private static void SaveMap(RobustIntegrationTest.ServerIntegrationInstance server, ResPath path)
    {
        var maps = server.System<SharedMapSystem>();
        var uid = maps.CreateMap(out var map, runMapInit: false);
        try
        {
            var grid = server.System<SharedMapSystem>().CreateGridEntity(map);
            var gravity = server.EntMan.EnsureComponent<GravityComponent>(grid.Owner);
            gravity.Enabled = true;
            gravity.Inherent = true;
            var tile = new Tile(server.ResolveDependency<ITileDefinitionManager>()["FloorAsteroidSand"].TileId);
            for (var y = 0; y < 10; y++)
            for (var x = 0; x < 10; x++)
                maps.SetTile(grid, new Vector2i(x, y), tile);
            Assert.That(server.System<MapLoaderSystem>().TrySaveMap(uid, path), Is.True);
        }
        finally
        {
            maps.DeleteMap(map);
        }
    }

    public void Dispose()
    {
        _resources.UserData.Delete(_surface);
        _resources.UserData.Delete(_lower);
    }
}

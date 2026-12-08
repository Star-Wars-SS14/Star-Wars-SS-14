using System;
using System.Linq;
using System.Numerics;
using Content.Server._SW.ZLevels;
using Content.Shared._SW.ZLevels;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._SW.ZLevels;

[TestFixture]
public sealed class SWZDraftTest
{
    [Test]
    public async Task PlainMappingCanCreateSaveAndReopenASeparateLowerFloor()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var maps = server.System<SharedMapSystem>();
        var world = server.System<SharedTransformSystem>();
        var drafts = server.System<SWZDraftSystem>();
        var layers = server.System<MapLayerSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();

        await server.WaitAssertion(() =>
        {
            var owner = new NetUserId(Guid.NewGuid());
            var stranger = new NetUserId(Guid.NewGuid());
            maps.CreateMap(out var surface, runMapInit: false);
            var startingGrid = server.MapMan.CreateGridEntity(surface);
            var origin = new Vector2(0.5f, 0.5f);
            world.SetWorldPosition(startingGrid, origin);
            var cell = new Vector2i(3, 2);
            var floor = new Tile(tiles["Plating"].TileId);
            maps.SetTile(startingGrid, cell, floor);
            var top = new MapCoordinates(new Vector2(4, 3), surface);

            Assert.That(drafts.Register(owner, new() { [0] = surface }), Is.True);
            Assert.That(drafts.TryAddLevel(stranger, top, -1, out _), Is.False);
            Assert.That(drafts.TryAddLevel(owner, top, -1, out var lower), Is.True);
            Assert.That(drafts.TryAddLevel(owner, top, -1, out _), Is.False, "Do not replace an existing edited floor.");
            Assert.That(lower.Position, Is.EqualTo(top.Position));
            Assert.That(drafts.TrySave(stranger, lower), Is.False);
            var lowerGrid = server.MapMan.GetAllGrids(lower.MapId).Single();
            Assert.That(world.GetWorldPosition(lowerGrid), Is.EqualTo(origin));
            Assert.That(maps.IsPaused(lower.MapId), Is.True);
            Assert.That(maps.IsInitialized(lower.MapId), Is.False);
            var edit = new Tile(tiles["FloorCaveDrought"].TileId);
            maps.SetTile(lowerGrid, cell, edit);
            Assert.That(drafts.TrySave(owner, lower), Is.True);
            Assert.That(drafts.TryOpenLatest(stranger, out _), Is.False);

            // No live map, camera state or in-memory workspace survives this step.
            maps.DeleteMap(lower.MapId);
            maps.DeleteMap(surface);
            Assert.That(drafts.TryOpenLatest(owner, out var reopened), Is.True);
            Assert.That(reopened.Position, Is.EqualTo(lower.Position));
            Assert.That(layers.TryGetLayer(reopened.MapId, out var newRoot, out var level), Is.True);
            Assert.That(level, Is.EqualTo(-1));
            Assert.That(newRoot, Is.Not.EqualTo(reopened.MapId));
            var savedTop = server.MapMan.GetAllGrids(newRoot).Single();
            var savedLower = server.MapMan.GetAllGrids(reopened.MapId).Single();
            Assert.That(maps.GetTileRef(savedTop, cell).Tile.TypeId, Is.EqualTo(floor.TypeId));
            Assert.That(maps.GetTileRef(savedLower, cell).Tile.TypeId, Is.EqualTo(edit.TypeId));
            Assert.That(world.GetWorldPosition(savedLower), Is.EqualTo(origin));
            Assert.That(maps.IsInitialized(reopened.MapId), Is.False);
            Assert.That(server.EntMan.GetComponent<SWZLayerNavigationComponent>(maps.GetMap(reopened.MapId)).HasAbove, Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task UpperFloorCoversOnlyOccupiedCellsAndRebuildsAfterReopen()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var maps = server.System<SharedMapSystem>();
        var world = server.System<SharedTransformSystem>();
        var drafts = server.System<SWZDraftSystem>();
        var layers = server.System<MapLayerSystem>();
        var roof = server.System<SharedRoofSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var owner = new NetUserId(Guid.NewGuid());
        var origin = new Vector2(0.5f, -0.5f);
        var covered = new Vector2i(-2, 4);
        var opening = covered + new Vector2i(1, 0);
        var manuallyRoofed = covered + new Vector2i(2, 0);
        var floor = new Tile(tiles["Plating"].TileId);
        var surface = MapId.Nullspace;
        var upstairs = MapCoordinates.Nullspace;

        await server.WaitAssertion(() =>
        {
            maps.CreateMap(out surface, runMapInit: false);
            var ground = server.MapMan.CreateGridEntity(surface);
            world.SetWorldPosition(ground, origin);
            maps.SetTile(ground, covered, floor);
            maps.SetTile(ground, opening, floor);
            maps.SetTile(ground, manuallyRoofed, floor);
            var manual = server.EntMan.EnsureComponent<RoofComponent>(ground.Owner);
            roof.SetRoof((ground.Owner, ground.Comp, manual), manuallyRoofed, true);
            var at = new MapCoordinates(origin + covered + new Vector2(0.5f), surface);

            Assert.That(drafts.Register(owner, new() { [0] = surface }), Is.True);
            Assert.That(drafts.TryAddLevel(new NetUserId(Guid.NewGuid()), at, 1, out _), Is.False);
            Assert.That(drafts.TryAddLevel(owner, at, 1, out upstairs), Is.True);
            Assert.That(drafts.TryAddLevel(owner, at, 1, out _), Is.False);
            Assert.That(drafts.TryAddLevel(owner, at, 2, out _), Is.False);
            Assert.That(upstairs.Position, Is.EqualTo(at.Position));
            Assert.That(server.EntMan.GetComponent<SWZLayerNavigationComponent>(maps.GetMap(surface)).HasAbove, Is.True);
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var ground = server.MapMan.GetAllGrids(surface).Single();
            var upper = server.MapMan.GetAllGrids(upstairs.MapId).Single();
            var authored = server.EntMan.GetComponent<RoofComponent>(ground.Owner);
            Assert.That(world.GetWorldPosition(upper.Owner), Is.EqualTo(origin));
            Assert.That(roof.IsRooved((ground.Owner, ground.Comp, authored), covered), Is.True);
            Assert.That(roof.IsRooved((ground.Owner, ground.Comp, authored), opening), Is.False);
            Assert.That(roof.IsRooved((ground.Owner, ground.Comp, authored), manuallyRoofed), Is.True);

            maps.SetTile(upper, opening, floor);
            maps.SetTile(upper, covered, Tile.Empty);
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var ground = server.MapMan.GetAllGrids(surface).Single();
            var authored = server.EntMan.GetComponent<RoofComponent>(ground.Owner);
            Assert.That(roof.IsRooved((ground.Owner, ground.Comp, authored), opening), Is.True);
            Assert.That(roof.IsRooved((ground.Owner, ground.Comp, authored), covered), Is.False);
            Assert.That(roof.IsRooved((ground.Owner, ground.Comp, authored), manuallyRoofed), Is.True);
            Assert.That(drafts.TrySave(owner, upstairs), Is.True);

            maps.DeleteMap(upstairs.MapId);
            maps.DeleteMap(surface);
            Assert.That(drafts.TryOpenLatest(owner, out upstairs), Is.True);
            Assert.That(layers.TryGetLayer(upstairs.MapId, out surface, out var level), Is.True);
            Assert.That(level, Is.EqualTo(1));
            Assert.That(maps.IsPaused(upstairs.MapId), Is.True);
            var reopenedGround = server.MapMan.GetAllGrids(surface).Single();
            Assert.That(server.EntMan.HasComponent<SWZOverheadRoofComponent>(reopenedGround.Owner), Is.False,
                "Derived geometry must not enter the saved YAML.");
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var ground = server.MapMan.GetAllGrids(surface).Single();
            var authored = server.EntMan.GetComponent<RoofComponent>(ground.Owner);
            Assert.That(roof.IsRooved((ground.Owner, ground.Comp, authored), opening), Is.True);
            Assert.That(roof.IsRooved((ground.Owner, ground.Comp, authored), covered), Is.False);
            Assert.That(roof.IsRooved((ground.Owner, ground.Comp, authored), manuallyRoofed), Is.True);
            maps.DeleteMap(upstairs.MapId);
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var ground = server.MapMan.GetAllGrids(surface).Single();
            var authored = server.EntMan.GetComponent<RoofComponent>(ground.Owner);
            Assert.That(roof.IsRooved((ground.Owner, ground.Comp, authored), opening), Is.False);
            Assert.That(roof.IsRooved((ground.Owner, ground.Comp, authored), manuallyRoofed), Is.True);
        });
        await pair.CleanReturnAsync();
    }
}

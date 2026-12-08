using System.Numerics;
using Content.Server.Administration;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._SW.ZLevels;
using Content.Shared.Administration;
using Content.Shared.Atmos;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.Console;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.ZLevels;

/// <summary>Explicit local mapper entry point. No preset or existing station is modified.</summary>
[AdminCommand(AdminFlags.Server | AdminFlags.Mapping)]
public sealed class SWZTestCommand : IConsoleCommand
{
    [Dependency] private readonly IEntityManager _entities = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;

    public string Command => "swztest";
    public string Description => "Loads an isolated two-floor excavation test.";
    public string Help => "swztest";

    public void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 0 || shell.Player?.AttachedEntity is not { } player)
        {
            shell.WriteError("Run swztest with no arguments as a player on a local test server.");
            return;
        }

        var stacks = _entities.System<SWZStackSystem>();
        if (!stacks.TryLoad(_prototypes.Index<SWZStackPrototype>("SWZBalmorraDemo"), out var root))
        {
            shell.WriteError("Could not load the excavation test.");
            return;
        }

        var entrance = new MapCoordinates(new Vector2(2.5f, 4.5f), root);
        var layers = _entities.System<MapLayerSystem>();
        var maps = _entities.System<SharedMapSystem>();
        var atmos = _entities.System<AtmosphereSystem>();
        var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
        air.SetMoles(Gas.Oxygen, Atmospherics.MolesCellStandard * 0.21f);
        air.SetMoles(Gas.Nitrogen, Atmospherics.MolesCellStandard * 0.79f);
        atmos.SetMapAtmosphere(maps.GetMap(root), false, air);
        if (layers.TryOffsetLayer(entrance, -1, out var underground))
            atmos.SetMapAtmosphere(maps.GetMap(underground.MapId), false, air);

        var transform = _entities.System<SharedTransformSystem>();
        transform.SetMapCoordinates(player, entrance);
        var shovel = _entities.SpawnEntity("Shovel", transform.ToCoordinates(entrance));
        _entities.System<SharedHandsSystem>().TryPickupAnyHand(player, shovel);
        shell.WriteLine($"Excavation range loaded on map {root}. Open shafts at (3.5, 4.5) and (7.5, 4.5), or choose your own.");
    }
}

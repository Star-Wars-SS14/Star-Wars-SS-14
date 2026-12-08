# SW14 engine extensions

`Directory.Build.targets` links the Z-level topology into the pinned RobustToolbox
`Robust.Shared` assembly and its tests. The project references already used by SW14
load that assembly on both client and server. No gitlink changes, manual patching, or
edits in the engine checkout are needed.

From the SW14 repository root:

```sh
git submodule update --init --recursive
dotnet test RobustToolbox/Robust.UnitTesting/Robust.UnitTesting.csproj --filter FullyQualifiedName~MapLayerSystemTests
```

A map not registered in a stack is implicitly at Z=0. Register already-loaded,
XY-aligned maps with `TryAddLayer(root, z, member)`. Resolve a neighbour without
changing coordinates with `TryOffsetLayer`. The topology is runtime-only and says
nothing about passability, rendering or movement.

## Playable vertical slice

In a local development round, run `swztest` as a player with Mapping/Server permission.
It starts an isolated two-map fixture; it does not replace Balmorra or load automatically.
Use a shovel on the surface ground to open a shaft. Use an empty hand on its marker to
climb. Shovel dense soil below to walk through the tunnel. On the surface, use the
shovel on an unoccupied shaft marker to seal it; from below, shovel the floor under a
sealed opening to reopen it. Two shafts resolve to the same lower map without manual
links. Native single-layer maps are unchanged.

The prototype uses explicit climbing, not physics-driven falls. Cross-layer rendering,
atmosphere exchange, moving stacks and persistence are outside this slice. Each layer
simulates its own atmosphere. Reset the local round when finished with the test map.

```sh
dotnet test Content.IntegrationTests/Content.IntegrationTests.csproj --filter FullyQualifiedName~SWZExcavationTest
```

## Old Balmorra mine

Loading the real `oldBalmora` gameplay map attaches `oldBalmorraUnderground.yml`
at Z=-1. Two shafts are already open by the old mine sign, at map coordinates
`(67, -183)` and `(71, -179)`. Surface layout and spawnpoints are unchanged. A separate compatibility commit
removes four stale throw states from the saved surface. The lower map has solid boundaries, a connected gallery, two shovels and
diggable deposits. Only cave floor with a matching lower tile can become a shaft.
Backfilling restores the exact original upper tile. The mine has separate air and
is removed when its parent map is removed.

```sh
dotnet test Content.IntegrationTests/Content.IntegrationTests.csproj --filter "FullyQualifiedName~SWZOldBalmorraMineTest|FullyQualifiedName~SWZExcavationTest"
```

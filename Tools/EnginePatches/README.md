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

# Z-level engine prototype

This branch starts from the SW14 fork's master at `2790c6c7`, with RobustToolbox pinned to
`dbde8023ed256ac69ae4b419422c936f78361653`. The engine patch is kept separate from the
submodule pin until there is an engine remote to host its commit.

From a clean SW14 checkout on this branch:

```sh
git submodule update --init --recursive
git -C RobustToolbox apply --check ../Tools/EnginePatches/0001-map-layer-topology.patch
git -C RobustToolbox apply ../Tools/EnginePatches/0001-map-layer-topology.patch
dotnet test RobustToolbox/Robust.UnitTesting/Robust.UnitTesting.csproj --filter FullyQualifiedName~MapLayerSystemTests
```

The new runtime API makes unregistered maps standalone at Z=0. A loader or game system
can register live, aligned 2D maps with `TryAddLayer(root, z, member)` and use
`TryOffsetLayer(source, offset, out destination)` to find a position on another layer.
The operation preserves XY, performs constant-time lookup, and does not imply that
traversal is possible. Duplicate levels and membership are rejected. Map removal
invalidates the affected topology without deleting other maps.

No gameplay or map format changes are enabled by this patch. It does not implement
map-file loading, persistence, replication, rendering, digging or movement. The next
slice is a loader test that registers two real aligned maps from a definition while old
map files require no changes.

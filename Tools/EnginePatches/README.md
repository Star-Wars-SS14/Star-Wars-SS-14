# SW14 engine extensions

`Directory.Build.targets` links the Z-level topology into the pinned RobustToolbox
`Robust.Shared` assembly and its tests without changing the engine gitlink.

A map outside a stack is implicitly Z=0. The runtime topology links XY-aligned
maps with `TryAddLayer(root, z, member)` and resolves neighbours with
`TryOffsetLayer`. Maps may opt in to an authored stack through the stack prototypes.

## Mapping and saving

Use `mapping <id> [path]` to create a mapping session or open a saved map.
The mapping toolbar can create floors above or below and switch between them.
`savemap <mapId> <path>` saves the complete stack on the server; use the same path
with `mapping <id> <path>` to reopen it. The standalone YAML at that path contains
Z=0; the other levels are stored alongside it in the server's stack save data.

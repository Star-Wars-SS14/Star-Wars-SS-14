using System.Collections.Generic;
using Robust.Shared.Maths;

namespace Content.Server._SW.ZLevels;

/// <summary>Grid cells visually opened to a lower layer but not exposed to map vacuum.</summary>
[RegisterComponent]
public sealed partial class SWZRiftAtmosphereComponent : Component
{
    [DataField] public HashSet<Vector2i> Cells = new();
}

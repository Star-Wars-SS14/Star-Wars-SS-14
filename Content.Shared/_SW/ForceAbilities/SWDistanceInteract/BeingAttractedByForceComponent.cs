using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Content.Shared._SW.ForceAbilities;

[RegisterComponent]
public sealed partial class BeingAttractedByForceComponent : Component
{
    public EntityUid? User = default!;
    public bool OwnsPickupBlock;

}

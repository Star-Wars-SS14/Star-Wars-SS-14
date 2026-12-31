using Content.Server._SW.GunPreparation;
using Robust.Shared.GameStates;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Content.Shared._SW.GunPreparation;
[RegisterComponent, NetworkedComponent]
public sealed partial class SWPreparationWieldGunUserComponent : Component
{
    public Entity<SWGunWieldPreparationComponent>? Gun = null;
}

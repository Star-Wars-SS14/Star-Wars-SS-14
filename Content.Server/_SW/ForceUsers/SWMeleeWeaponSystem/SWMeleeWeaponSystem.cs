using Content.Server.Weapons.Melee;
using Content.Shared._SW.ForceAbilities.SWMeleeWeaponSystem;
using Content.Shared.Popups;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Content.Server._SW.Force.Systems;

public sealed partial class SWMeleeWeaponSystem : SWSharedMeleeWeaponSystem
{
    public override void Initialize()
    {
        base.Initialize();
        InitializeSaberEffects();
    }
}

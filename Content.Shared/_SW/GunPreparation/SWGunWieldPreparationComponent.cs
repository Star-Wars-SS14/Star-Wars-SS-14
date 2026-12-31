using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Content.Server._SW.GunPreparation;
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SWGunWieldPreparationComponent : Component
{
    [DataField]
    public string Action = "SWPrepareGun";

    [DataField]
    public TimeSpan PreparationTime = TimeSpan.FromSeconds(2.5);

    [AutoNetworkedField] public bool Prepared = false;

    public EntityUid? ActionEntity = null;
    public EntityUid? SelfActionEntity = null;
    public EntityUid? CurrentUser = null;
    public DoAfterId? PreparationDoAfter;
}

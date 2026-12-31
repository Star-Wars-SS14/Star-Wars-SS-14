using System;
using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._SW.ForceAbilities;

[RegisterComponent, NetworkedComponent]
public sealed partial class SWWeaponBlockComponent : Component
{
    [DataField]
    public ResPath? BlockInhand;

    [DataField]
    public bool RequiresForceUser = true;

    /// <summary>
    /// Whether the block inputs require the weapon to be active via ItemToggle.
    /// </summary>
    [DataField]
    public bool RequiresActivation = false;

    [DataField]
    public bool BlocksMelee = true;

    [DataField]
    public bool BlocksProjectiles = false;

    [DataField]
    public float ProjectileReflectProb = 1f;

    public EntityUid? CurrentUser = null;

    public float? StoredReflectProb = null;

    [DataField]
    public float BlockDuration = 5f;

    public TimeSpan BlockEndTime;

    [DataField]
    public float DelayBetweenBlocks = 1f;

    public TimeSpan NextReflectionAvailable;

    [ViewVariables]
    public bool IsBlocking = false;

    [DataField]
    public Angle? DirectedReflectSpread;

    public Vector2? ReflectAim;
    public TimeSpan ReflectAimTime;
}

[Serializable, NetSerializable]
public enum SWWeaponBlockVisuals : byte
{
    Blocking,
}

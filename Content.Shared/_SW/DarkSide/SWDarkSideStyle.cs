using Content.Shared._SW.DarkSide;
using Robust.Shared.Maths;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Shared.Preferences.Loadouts;

public sealed partial class LoadoutPrototype
{
    [DataField("swDarkSide")]
    public SWDarkSideStyle? SWDarkSide;
}

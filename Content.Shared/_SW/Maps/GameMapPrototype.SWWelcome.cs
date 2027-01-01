using Robust.Shared.Audio;
using Robust.Shared.Localization;

namespace Content.Shared.Maps;

public sealed partial class GameMapPrototype
{
    [DataField("swWelcomeMessage")]
    public LocId? SWWelcomeMessage;

    [DataField("swWelcomeSound")]
    public SoundSpecifier? SWWelcomeSound;
}

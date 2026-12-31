using Robust.Shared.Audio;

namespace Content.Server._SW.LastRadio;

[RegisterComponent]
public sealed partial class SWLastRadioComponent : Component
{
    public EntityUid? Action;
    public EntityUid? Headset;
}

[RegisterComponent]
public sealed partial class SWLastRadioSoundsComponent : Component
{
    [DataField(required: true)] public SoundSpecifier Male = default!;
    [DataField(required: true)] public SoundSpecifier Female = default!;
}

using Content.Shared.Radio;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._SW.Artillery;

[RegisterComponent]
public sealed partial class SWStrikeWarningComponent : Component
{
    [DataField] public List<ProtoId<RadioChannelPrototype>> Channels = new();
    [DataField(required: true)] public float Lead;
    [DataField(required: true)] public float Cooldown;
    [DataField] public Color Color = Color.Red;
    [DataField] public SoundSpecifier? Sound;
}

/// <summary>Shared warning deadline for all orbital strikes on this map.</summary>
[RegisterComponent]
public sealed partial class SWStrikeWarningCooldownComponent : Component
{
    public TimeSpan NextWarning;
    public TimeSpan NextGhostWarning;
}

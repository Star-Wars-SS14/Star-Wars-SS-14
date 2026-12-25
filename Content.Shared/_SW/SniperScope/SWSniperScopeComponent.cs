namespace Content.Shared._SW.SniperScope;

/// <summary>Marks rifles that show the local scope while wielded in the active hand.</summary>
[RegisterComponent]
public sealed partial class SWSniperScopeComponent : Component
{
    [DataField] public SWSniperScopeStyle Style = SWSniperScopeStyle.Amber;
}

public enum SWSniperScopeStyle : byte
{
    Amber,
    Republic,
    Imperial
}

using Robust.Shared.Configuration;

namespace Content.Shared.CCVar;

public sealed partial class SWVars
{
    public const string VanillaHudStyle = "vanilla";
    public const string MinimalistHudStyle = "minimalist";

    public static bool IsVanillaHud(string style) => style is VanillaHudStyle or MinimalistHudStyle;

    /// <summary>The player's preferred in-game HUD style.</summary>
    public static readonly CVarDef<string> HudStyle =
        CVarDef.Create("sw.hud_style", "light", CVar.CLIENTONLY | CVar.ARCHIVE);
}

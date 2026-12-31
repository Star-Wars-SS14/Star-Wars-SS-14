using Content.Client._SW.DarkSide;
using Content.Client.Body;
using Content.Shared.Eye.Blinking;
using Robust.Shared.Maths;

namespace Content.Client.Eye.Blinking;

public sealed partial class ClientEyeBlinkingSystem
{
    public void SWRefreshEyelids(Entity<EyeBlinkingComponent> ent, EntityUid body, bool clear = false)
    {
        var baseColor = ent.Comp.EyelidsColor ?? Color.White;
        var style = clear ? null : EntityManager.System<SWDarkSideVisualSystem>().GetStyle(body);
        if (style == null && !clear && !HasComp<SWDarkSideAppliedComponent>(body))
            return;
        var color = baseColor;
        if (style != null)
        {
            EnsureComp<SWDarkSideAppliedComponent>(body);
            var fade = ent.Comp.BlinkSkinColorMultiplier;
            var tint = new Color(style.SkinTint.R * fade, style.SkinTint.G * fade, style.SkinTint.B * fade);
            color = Color.InterpolateBetween(baseColor, tint, Math.Clamp(style.SkinBlend, 0f, 1f));
        }

        for (var i = 0; _sprite.LayerMapTryGet(body, $"{LayerPrefix}-{i}", out var index, false); i++)
            _sprite.LayerSetColor(body, index, color);
    }
}

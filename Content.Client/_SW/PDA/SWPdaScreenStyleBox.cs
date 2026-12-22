using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._SW.PDA;

/// <summary>
/// CRT overlay for the PDA screen: scanlines, drifting sweep, vignette, faction tint.
/// Mirrors ColorSelectorStyleBox pattern: StyleBoxTexture + unique shader instance,
/// saves and restores the previous shader on each draw.
/// </summary>
public sealed class SWPdaScreenStyleBox : StyleBoxTexture
{
    private const string TexturePath = "/Textures/Interface/Nano/slider_fill.svg.96dpi.png";
    private const string ShaderId = "SWPdaScreen";

    private readonly ShaderInstance? _shader;
    private readonly IGameTiming _timing;

    private Vector4 _tint = new(1f, 0.23f, 0.28f, 1f);
    private Vector4 _tint2 = new(1f, 0.91f, 0.92f, 1f);

    public SWPdaScreenStyleBox()
    {
        _timing = IoCManager.Resolve<IGameTiming>();
        Texture = IoCManager.Resolve<IResourceCache>().GetResource<TextureResource>(TexturePath);
        SetPatchMargin(Margin.All, 12);

        var prototypes = IoCManager.Resolve<IPrototypeManager>();
        if (prototypes.TryIndex<ShaderPrototype>(ShaderId, out var prototype) && prototype != null)
            _shader = prototype.InstanceUnique();
    }

    /// <summary>
    /// Set the primary faction accent colour.
    /// </summary>
    public void SetTint(Color color)
    {
        _tint = new Vector4(color.R, color.G, color.B, color.A);
    }

    /// <summary>
    /// Set the secondary faction colour (silk/sdim) used for the sweep band highlight.
    /// </summary>
    public void SetTint2(Color color)
    {
        _tint2 = new Vector4(color.R, color.G, color.B, color.A);
    }

    protected override void DoDraw(DrawingHandleScreen handle, UIBox2 box, float uiScale)
    {
        if (_shader == null)
            return;

        var old = handle.GetShader();
        handle.UseShader(_shader);

        _shader.SetParameter("time", (float) _timing.RealTime.TotalSeconds);
        _shader.SetParameter("tint", _tint);
        _shader.SetParameter("tint2", _tint2);

        base.DoDraw(handle, box, uiScale);
        handle.UseShader(old);
    }
}

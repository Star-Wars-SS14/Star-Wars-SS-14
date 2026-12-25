using System.Numerics;
using Content.Client._SW.GlobalWar.UI;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.Client._SW.Pazaak;

/// <summary>Original, resolution-independent card art shared by the hand and lobby.</summary>
internal static class SWPazaakCardArt
{
    public static void Draw(DrawingHandleScreen h, Vector2 pos, Vector2 size, float scale, int card, bool selected = false, bool hover = false, bool main = false)
    {
        var brass = Color.FromHex(selected ? "#F4CF82" : hover ? "#D3B578" : "#8D7955");
        var face = Color.FromHex(main ? "#285A46" : card > 10 ? "#31575B" : card < 0 ? "#683C39" : "#24515C");
        var color = Color.FromHex(main ? "#B8DBB0" : card > 10 ? "#C6E3DB" : card < 0 ? "#F1A899" : "#9DDDE4");
        void Rect(float x, float y, float w, float ht, Color c, bool fill = true) =>
            h.DrawRect(UIBox2.FromDimensions(pos + new Vector2(x, y) * scale, new Vector2(w, ht) * scale), c, fill);
        var w = size.X;
        var ht = size.Y;
        Rect(3, 4, w - 3, ht - 4, Color.FromHex("#09201E"));
        Rect(0, 0, w - 2, ht - 2, Color.FromHex("#291F18"));
        Rect(1, 1, w - 2, ht - 2, brass, false);
        Rect(3, 3, w - 8, ht - 8, face);
        Rect(5, 5, w - 12, ht - 12, color, false);
        var cx = w / 2; var cy = ht / 2;
        void Line(float x1, float y1, float x2, float y2) => h.DrawLine(pos + new Vector2(x1, y1) * scale, pos + new Vector2(x2, y2) * scale, color);
        Line(cx, cy - 19, cx + 15, cy); Line(cx + 15, cy, cx, cy + 19);
        Line(cx, cy + 19, cx - 15, cy); Line(cx - 15, cy, cx, cy - 19);
        if (card > 10)
        {
            Rect(7, ht - 10, (w - 14) / 2, 3, Color.FromHex("#7BCFD1"));
            Rect(w / 2, ht - 10, (w - 14) / 2, 3, Color.FromHex("#EA8C7A"));
        }
        var label = main ? card.ToString() : card > 10 ? $"±{card - 10}" : card > 0 ? $"+{card}" : card.ToString();
        var font = SWGlobalWarConsoleStyle.Bold(w < 55 ? 14 : 23);
        var dim = h.GetDimensions(font, label, scale);
        Rect(cx - dim.X / scale / 2 - 2, cy - dim.Y / scale / 2, dim.X / scale + 4, dim.Y / scale, face);
        h.DrawString(font, pos + new Vector2(w * scale / 2 - dim.X / 2, ht * scale / 2 - dim.Y / 2), label, scale, Color.FromHex("#FFF3D7"));
        var small = SWGlobalWarConsoleStyle.Bold(9);
        h.DrawString(small, pos + new Vector2(8, 8) * scale, label, scale, color);
        var indexSize = h.GetDimensions(small, label, scale);
        h.DrawString(small, pos + new Vector2((w - 8) * scale - indexSize.X, (ht - 18) * scale), label, scale, color);
    }
}

public sealed class SWPazaakCardButton : Button
{
    public int Card;
    public bool Selected;

    protected override void Draw(DrawingHandleScreen handle)
    {
        var hover = DrawMode is DrawModeEnum.Hover or DrawModeEnum.Pressed;
        SWPazaakCardArt.Draw(handle, Vector2.Zero, PixelSize / UIScale, UIScale, Card, Selected, hover);
    }
}

public sealed class SWPazaakWelcome : Control
{
    public SWPazaakWelcome() { MinHeight = 210; MouseFilter = MouseFilterMode.Ignore; }
    protected override void Draw(DrawingHandleScreen h)
    {
        base.Draw(h);
        var s = UIScale;
        var w = PixelWidth / s;
        var ht = PixelHeight / s;
        h.DrawRect(UIBox2.FromDimensions(Vector2.Zero, PixelSize), Color.FromHex("#103C3A"));
        h.DrawRect(UIBox2.FromDimensions(new Vector2(5, 5) * s, new Vector2(w - 10, ht - 10) * s), Color.FromHex("#8D7955"), false);
        h.DrawRect(UIBox2.FromDimensions(new Vector2(10, 10) * s, new Vector2(w - 20, ht - 20) * s), Color.FromHex("#41645A"), false);
        var x = w / 2 - 107;
        SWPazaakCardArt.Draw(h, new Vector2(x, 36) * s, new Vector2(90, 132), s, 4);
        SWPazaakCardArt.Draw(h, new Vector2(x + 67, 25) * s, new Vector2(90, 132), s, 13);
        SWPazaakCardArt.Draw(h, new Vector2(x + 134, 36) * s, new Vector2(90, 132), s, -5);
    }
}

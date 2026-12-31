using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.Client._SW.PDA;

/// <summary>
/// Measures its child with infinite width so scrolling text keeps its full size,
/// but reports zero width to the parent so the ticker never squeezes sibling controls.
/// </summary>
public sealed class SWPdaTickerClip : Container
{
    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var childSize = Vector2.Zero;
        foreach (var child in Children)
        {
            child.Measure(new Vector2(float.PositiveInfinity, availableSize.Y));
            childSize = Vector2.Max(childSize, child.DesiredSize);
        }

        return new Vector2(0, childSize.Y);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        foreach (var child in Children)
        {
            child.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(child.DesiredSize.X, finalSize.Y)));
        }

        return finalSize;
    }
}

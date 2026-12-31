using System.Diagnostics.CodeAnalysis;
using Content.Shared._SW.Species;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using System.Linq;
using System.Numerics;
using YamlDotNet.Core.Tokens;


[DataDefinition]
[Serializable, NetSerializable]
public sealed partial class SWHumanTonedReducedSkinColoration : ISkinColorationStrategy
{
    [DataField]
    public Color ValidSkinColor = Color.FromHsv(new Vector4(0.07f, 0.2f, 1f, 1f));

    [DataField]
    public float MinTone = 0f;

    [DataField]
    public float MaxTone = 25f;
    public SkinColorationStrategyInput InputType => SkinColorationStrategyInput.Unary;

    public bool VerifySkinColor(Color color, [NotNullWhen(false)] out string? reason)
    {
        var tmp = new HumanTonedSkinColoration();
        var tone = tmp.ToUnary(color);
        var valid = MinTone <= tone && tone <= MaxTone;
        reason = valid ? null : Loc.GetString("sw-skin-color-invalid-tone");
        return valid;
    }

    public Color ClosestSkinColor(Color color)
    {
        float unary = ToUnary(color);

        return FromUnary(unary);
    }

    public Color FromUnary(float color)
    {
        color /= 100; //normalize it to be in [0, 1], 100 - max human tone
        var new_tone = (int)float.Lerp(MinTone, MaxTone, color);

        var tmp = new HumanTonedSkinColoration();
        return tmp.FromUnary(new_tone);
    }

    public float ToUnary(Color color)
    {
        var tmp = new HumanTonedSkinColoration();
        var c = tmp.ToUnary(color) / (MaxTone - MinTone);
        var new_tone = float.Lerp(0, 100, c);
        return new_tone;
    }
}


[DataDefinition]
[Serializable, NetSerializable]
public sealed partial class SWColorLimitsSkinColoration : ISkinColorationStrategy
{
    [DataField]
    public SWNumberIntervalSet HueLimit = new SWNumberIntervalSet(0, 1);

    [DataField]
    public SWNumberIntervalSet SaturationLimit = new SWNumberIntervalSet(0, 1);

    [DataField]
    public SWNumberIntervalSet ValueLimit = new SWNumberIntervalSet(0, 1);

    // Keep clamped HSV values inside the valid interval when RGB serialization may round them.
    [DataField]
    public float ClampInset = 0f;

    public SkinColorationStrategyInput InputType => SkinColorationStrategyInput.Color;

    public bool VerifySkinColor(Color color, [NotNullWhen(false)] out string? reason)
    {
        var valid = FitLimits(color);
        reason = valid ? null : Loc.GetString("sw-skin-color-invalid-hsv");
        return valid;
    }

    public Color ClosestSkinColor(Color color)
    {
        var clampedColor = HumanoidCharacterAppearance.ClampColor(color);
        if (ClampInset > 0f && ((ISkinColorationStrategy) this).VerifyClampedSkinColor(clampedColor, out _))
            return clampedColor;

        var hsv = Color.ToHsv(color);
        var h = hsv.X;
        var s = hsv.Y;
        var v = hsv.Z;

        var hLimits = HueLimit;
        var sLimits = SaturationLimit;
        var vLimits = ValueLimit;

        float closestH = ClosestValueInIntervalSet(h, hLimits);
        float closestS = ClosestValueInIntervalSet(s, sLimits);
        float closestV = ClosestValueInIntervalSet(v, vLimits);

        return Color.FromHsv(new Vector4(closestH, closestS, closestV, 1.0f));
    }

    private float ClosestValueInIntervalSet(float value, SWNumberIntervalSet intervalSet)
    {
        if (intervalSet == null || intervalSet.Intervals.Count == 0)
            return value;

        float closestValue = value;
        float minDistance = float.MaxValue;

        foreach (var interval in intervalSet.Intervals)
        {
            var inset = Math.Clamp(ClampInset, 0f, Math.Max(0f, (interval.Right - interval.Left) / 2f));
            float clampedValue = Math.Clamp(value, interval.Left + inset, interval.Right - inset);
            float distance = Math.Abs(value - clampedValue);

            if (distance < minDistance)
            {
                minDistance = distance;
                closestValue = clampedValue;
            }
        }

        return closestValue;
    }

    public Color GenerateValidColorLimits()
    {

        var h = HueLimit.Intervals.First().Left;
        var s = SaturationLimit.Intervals.First().Left;
        var v = ValueLimit.Intervals.First().Left;

        return Color.FromHsv(new Vector4(h, s, v, 1.0f));
    }

    public bool FitLimits(Color color)
    {
        var hsv = Color.ToHsv(color);
        bool hFit = HueLimit.Contains(hsv.X);
        bool sFit = SaturationLimit.Contains(hsv.Y);
        bool vFit = ValueLimit.Contains(hsv.Z);

        return hFit && sFit && vFit;
    }
}

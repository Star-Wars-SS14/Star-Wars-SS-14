#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._SW.PDA;
using Content.Shared._SW.PDA;
using NUnit.Framework;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._SW;

[TestFixture]
[NonParallelizable]
public sealed class SWPdaMenuLayoutTest
{
    [Test]
    public async Task FactionNameRightButtonsAndTickerFitAt150And200Percent()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            InLobby = true,
            Dirty = true,
        });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            foreach (var factionName in new[] { "Imperial Intelligence", "Имперская разведка" })
            {
                var menu = new SWPdaMenu();
                try
                {
                    menu.UpdateState(new SWPdaBoundUserInterfaceState
                    {
                        FactionName = factionName,
                        FactionId = "EmpireFaction",
                        FactionStyleId = "empire",
                        FactionColor = "#ff0000",
                        FactionSilkColor = "#ffffff",
                        ChassisColor = "#2b3138",
                        BankCardRevision = 1,
                        HasBankCard = true,
                        PropagandaLines = new List<string> { "Long propaganda line that scrolls across the ticker." },
                    });

                    // Client area 1800x1200 at 150% leaves 1200x800 virtual units, at 200% leaves 900x600.
                    // Fit shrinks the 980px minimum to the available width minus 16px of margins.
                    CheckLayout(menu, new Vector2(980, 540), new Vector2(1200, 800), factionName);
                    CheckLayout(menu, new Vector2(884, 540), new Vector2(900, 600), factionName);
                }
                finally
                {
                    menu.Dispose();
                }
            }
        });

        await pair.CleanReturnAsync();
    }

    private static void CheckLayout(SWPdaMenu menu, Vector2 windowSize, Vector2 screenSize, string factionName)
    {
        menu.MinSize = Vector2.Min(new Vector2(980, 540), screenSize - new Vector2(16));
        menu.SetSize = Vector2.Min(new Vector2(980, 540), screenSize - new Vector2(16));
        foreach (var control in Descendants(menu).Reverse())
            control.InvalidateMeasure();
        menu.InvalidateMeasure();
        menu.Measure(new Vector2(float.PositiveInfinity, float.PositiveInfinity));
        menu.Arrange(UIBox2.FromDimensions(Vector2.Zero, windowSize));

        foreach (var name in new[]
                 {
                     "FlashlightRailButton", "EjectIdRailButton", "EjectBankRailButton",
                     "MainFlashlightButton", "MainEjectIdButton", "MainEjectBankButton",
                 })
        {
            var control = Find(menu, name);
            var rect = control.GlobalRect;
            Assert.That(rect.Left, Is.GreaterThanOrEqualTo(0f), $"{name} is clipped on the left at {windowSize}.");
            Assert.That(rect.Right, Is.LessThanOrEqualTo(menu.Size.X + 0.01f), $"{name} is clipped on the right at {windowSize}.");
            var desiredWidth = control.DesiredSize.X - control.Margin.Left - control.Margin.Right;
            Assert.That(control.Size.X, Is.GreaterThanOrEqualTo(desiredWidth - 0.01f), $"{name} is squeezed at {windowSize}.");
        }

        var faction = Find(menu, "FactionLabel");
        var status = Find(menu, "StatusFramePanel");
        Assert.That(faction.Size.X, Is.GreaterThan(300f), $"Faction name \"{factionName}\" has too little space at {windowSize}.");
        Assert.That(status.GlobalRect.Right, Is.LessThanOrEqualTo(menu.Size.X), $"Status block overflows at {windowSize}.");
        var factionRect = faction.GlobalRect;
        Assert.That(factionRect.Left, Is.GreaterThanOrEqualTo(0f), $"Faction name starts off-screen at {windowSize}.");

        var model = Find(menu, "ModelLabel");
        Assert.That(model.Size.X, Is.GreaterThan(100f), $"Model label has no space at {windowSize}.");
        Assert.That(model.GlobalRect.Right, Is.LessThanOrEqualTo(menu.Size.X + 0.01f), $"Model label overflows at {windowSize}.");

        var ticker = Find(menu, "TickerClip");
        var tickerRect = ticker.GlobalRect;
        Assert.That(tickerRect.Width, Is.GreaterThan(100f), $"Ticker is squeezed at {windowSize}.");
        Assert.That(tickerRect.Right, Is.LessThanOrEqualTo(menu.Size.X + 0.01f), $"Ticker overflows at {windowSize}.");

        var ticksA = Find(menu, "TickerTextA") as Label;
        Assert.That(ticksA, Is.Not.Null);
        Assert.That(ticksA!.DesiredSize.X, Is.GreaterThan(0f), "Ticker text did not measure.");
    }

    private static Control Find(Control root, string name)
    {
        return Descendants(root).Single(c => c.Name == name);
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (var child in root.Children)
        {
            yield return child;
            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }
}


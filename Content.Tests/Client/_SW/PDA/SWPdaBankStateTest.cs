using Content.Client._SW.PDA;
using NUnit.Framework;

namespace Content.Tests.Client._SW.PDA;

[TestFixture]
public sealed class SWPdaBankStateTest
{
    [Test]
    public void StateBeforeMessageShowsUnknownThenBalance()
    {
        var state = new SWPdaBankState();

        state.ApplyState(3, hasCard: true);
        Assert.That(state.HasCard, Is.True);
        Assert.That(state.IsBalanceKnown, Is.False, "A card alone must not show 0 as its balance.");

        state.ApplyMessage(3, hasCard: true, balance: 4321, currencyShortName: "cr");
        Assert.That(state.IsBalanceKnown, Is.True);
        Assert.That(state.Balance, Is.EqualTo(4321));
        Assert.That(state.CurrencyShortName, Is.EqualTo("cr"));
    }

    [Test]
    public void RepeatedStateSameRevisionKeepsKnownBalance()
    {
        var state = new SWPdaBankState();
        state.ApplyState(2, hasCard: true);
        state.ApplyMessage(2, hasCard: true, balance: 500, currencyShortName: "cr");

        state.ApplyState(2, hasCard: true);
        Assert.That(state.IsBalanceKnown, Is.True);
        Assert.That(state.Balance, Is.EqualTo(500));
    }

    [Test]
    public void MessageBeforeStateIsAppliedOnceStateArrives()
    {
        var state = new SWPdaBankState();

        state.ApplyMessage(4, hasCard: true, balance: 123, currencyShortName: "cr");
        Assert.That(state.IsBalanceKnown, Is.False);

        state.ApplyState(4, hasCard: true);
        Assert.That(state.HasCard, Is.True);
        Assert.That(state.IsBalanceKnown, Is.True);
        Assert.That(state.Balance, Is.EqualTo(123));
    }

    [Test]
    public void StaleMessageAfterRemovalDoesNotRestoreCard()
    {
        var state = new SWPdaBankState();
        state.ApplyState(1, hasCard: true);
        state.ApplyMessage(1, hasCard: true, balance: 1000, currencyShortName: "cr");

        state.ApplyState(2, hasCard: false);
        state.ApplyMessage(1, hasCard: true, balance: 1000, currencyShortName: "cr");

        Assert.That(state.HasCard, Is.False);
        Assert.That(state.IsBalanceKnown, Is.False);
        Assert.That(state.Revision, Is.EqualTo(2));
    }

    [Test]
    public void RapidCardReplacementIgnoresOldMessages()
    {
        var state = new SWPdaBankState();
        state.ApplyState(1, hasCard: true);
        state.ApplyMessage(1, hasCard: true, balance: 100, currencyShortName: "cr");

        // Eject advances to revision 2, inserting the new card advances to revision 3.
        state.ApplyState(3, hasCard: true);
        Assert.That(state.IsBalanceKnown, Is.False, "The new card must not reuse the old card's balance.");

        state.ApplyMessage(2, hasCard: false, balance: 0, currencyShortName: "cr");
        state.ApplyMessage(1, hasCard: true, balance: 100, currencyShortName: "cr");
        Assert.That(state.HasCard, Is.True);
        Assert.That(state.IsBalanceKnown, Is.False);

        state.ApplyMessage(3, hasCard: true, balance: 999, currencyShortName: "cr");
        Assert.That(state.IsBalanceKnown, Is.True);
        Assert.That(state.Balance, Is.EqualTo(999));
    }

    [Test]
    public void RemovalMessageBeforeStateIsAppliedWhenStateArrives()
    {
        var state = new SWPdaBankState();
        state.ApplyState(5, hasCard: true);
        state.ApplyMessage(5, hasCard: true, balance: 10, currencyShortName: "cr");

        state.ApplyMessage(6, hasCard: false, balance: 0, currencyShortName: "cr");
        state.ApplyState(6, hasCard: false);

        Assert.That(state.HasCard, Is.False);
        Assert.That(state.IsBalanceKnown, Is.False);

        state.ApplyMessage(5, hasCard: true, balance: 10, currencyShortName: "cr");
        Assert.That(state.HasCard, Is.False);
        Assert.That(state.IsBalanceKnown, Is.False);
    }

    [Test]
    public void ZeroBalanceIsKnown()
    {
        var state = new SWPdaBankState();
        state.ApplyState(1, hasCard: true);
        state.ApplyMessage(1, hasCard: true, balance: 0, currencyShortName: "cr");

        Assert.That(state.IsBalanceKnown, Is.True);
        Assert.That(state.Balance, Is.Zero);
    }

    [Test]
    public void OutOfOrderMessagesBeforeStateKeepTheNewestRevision()
    {
        var state = new SWPdaBankState();

        state.ApplyMessage(2, hasCard: true, balance: 200, currencyShortName: "cr");
        state.ApplyMessage(1, hasCard: true, balance: 100, currencyShortName: "cr");
        state.ApplyState(2, hasCard: true);

        Assert.That(state.IsBalanceKnown, Is.True);
        Assert.That(state.Balance, Is.EqualTo(200));
    }

    [Test]
    public void StaleStateDoesNotOverwriteNewerState()
    {
        var state = new SWPdaBankState();
        state.ApplyState(2, hasCard: true);
        state.ApplyMessage(2, hasCard: true, balance: 200, currencyShortName: "cr");

        state.ApplyState(1, hasCard: false);

        Assert.That(state.Revision, Is.EqualTo(2));
        Assert.That(state.HasCard, Is.True);
        Assert.That(state.IsBalanceKnown, Is.True);
        Assert.That(state.Balance, Is.EqualTo(200));
    }
}

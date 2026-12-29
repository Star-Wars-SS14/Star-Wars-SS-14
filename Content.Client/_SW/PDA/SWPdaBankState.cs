namespace Content.Client._SW.PDA;

/// <summary>
/// Synchronizes bank card presence from replicated UI state with the targeted balance message.
/// Both carry the same bank card slot revision; older messages are ignored and the balance stays
/// unknown until a message for the current revision arrives.
/// </summary>
public sealed class SWPdaBankState
{
    public const string DefaultCurrencyShortName = "₡";

    private readonly record struct BalanceSnapshot(uint Revision, bool HasCard, int Balance, string CurrencyShortName);
    private BalanceSnapshot? _pending;

    public bool HasState { get; private set; }
    public uint Revision { get; private set; }
    public bool HasCard { get; private set; }
    public bool IsBalanceKnown { get; private set; }
    public int Balance { get; private set; }
    public string CurrencyShortName { get; private set; } = DefaultCurrencyShortName;

    public void ApplyState(uint revision, bool hasCard)
    {
        if (HasState && revision < Revision)
            return;

        if (_pending is { } pending && revision < pending.Revision)
            return;

        if (!HasState || revision > Revision)
        {
            HasState = true;
            Revision = revision;
            ResetBalance();
        }

        HasCard = hasCard;
        if (!HasCard)
            ResetBalance();

        TryApplyPending();
    }

    public void ApplyMessage(uint revision, bool hasCard, int balance, string currencyShortName)
    {
        if (HasState && revision < Revision)
            return;

        if (_pending is { } pending && revision < pending.Revision)
            return;

        if (!HasState || revision > Revision)
        {
            _pending = new BalanceSnapshot(revision, hasCard, balance, currencyShortName);
            return;
        }

        // Same revision: the state owns card presence, the message only supplies the amount.
        if (!HasCard || !hasCard)
            return;

        SetBalance(balance, currencyShortName);
    }

    private void TryApplyPending()
    {
        if (_pending is not { } pending)
            return;

        if (pending.Revision < Revision)
        {
            _pending = null;
            return;
        }

        if (pending.Revision > Revision)
            return;

        _pending = null;
        if (!HasCard || !pending.HasCard)
            return;

        SetBalance(pending.Balance, pending.CurrencyShortName);
    }

    private void SetBalance(int balance, string currencyShortName)
    {
        Balance = balance;
        CurrencyShortName = string.IsNullOrEmpty(currencyShortName)
            ? DefaultCurrencyShortName
            : currencyShortName;
        IsBalanceKnown = true;
    }

    private void ResetBalance()
    {
        Balance = 0;
        CurrencyShortName = DefaultCurrencyShortName;
        IsBalanceKnown = false;
    }
}

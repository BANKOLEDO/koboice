namespace Koboice.Domain;

/// <summary>
/// A monetary amount in minor units (kobo) plus an ISO-4217 currency code.
/// Stored as a long so we never touch floating point for money.
/// </summary>
public readonly record struct Money(long MinorUnits, string Currency)
{
    public static Money Zero(string currency) => new(0, currency);

    public Money Add(Money other)
    {
        EnsureSameCurrency(other);
        return new Money(MinorUnits + other.MinorUnits, Currency);
    }

    public Money Multiply(int quantity)
    {
        if (quantity < 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        return new Money(MinorUnits * quantity, Currency);
    }

    private void EnsureSameCurrency(Money other)
    {
        if (!string.Equals(Currency, other.Currency, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Cannot combine {Currency} with {other.Currency}.");
    }

    public override string ToString() => $"{MinorUnits / 100m:0.00} {Currency}";
}

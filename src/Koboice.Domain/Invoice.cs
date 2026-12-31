namespace Koboice.Domain;

public enum InvoiceStatus
{
    Draft,
    Issued,
    Paid,
    Void
}

public sealed class Invoice
{
    private readonly List<InvoiceLine> _lines = new();

    private Invoice() { } // EF Core

    private Invoice(Guid id, Guid tenantId, string number, string currency, DateTimeOffset issuedAt)
    {
        Id = id;
        TenantId = tenantId;
        Number = number;
        Currency = currency;
        IssuedAt = issuedAt;
        Status = InvoiceStatus.Draft;
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Number { get; private set; } = default!;
    public string Currency { get; private set; } = default!;
    public InvoiceStatus Status { get; private set; }
    public DateTimeOffset IssuedAt { get; private set; }
    public DateTimeOffset? PaidAt { get; private set; }

    /// <summary>Optimistic concurrency token — two concurrent payments must not both win.</summary>
    public Guid Version { get; private set; } = Guid.NewGuid();

    public IReadOnlyList<InvoiceLine> Lines => _lines;

    public Money Total => _lines.Aggregate(
        Money.Zero(Currency),
        (sum, line) => sum.Add(line.LineTotal(Currency)));

    public static Invoice Create(Guid tenantId, string number, string currency, DateTimeOffset issuedAt)
    {
        if (string.IsNullOrWhiteSpace(number)) throw new ArgumentException("Invoice number is required.", nameof(number));
        if (string.IsNullOrWhiteSpace(currency)) throw new ArgumentException("Currency is required.", nameof(currency));
        return new Invoice(Guid.NewGuid(), tenantId, number.Trim(), currency.ToUpperInvariant(), issuedAt);
    }

    public void AddLine(string description, int quantity, long unitPriceMinor)
    {
        if (Status != InvoiceStatus.Draft)
            throw new InvalidOperationException("Lines can only be added to a draft invoice.");
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        if (unitPriceMinor < 0) throw new ArgumentOutOfRangeException(nameof(unitPriceMinor));

        _lines.Add(new InvoiceLine(Guid.NewGuid(), Id, description, quantity, unitPriceMinor));
    }

    public void Issue()
    {
        if (Status != InvoiceStatus.Draft)
            throw new InvalidOperationException("Only a draft invoice can be issued.");
        if (_lines.Count == 0)
            throw new InvalidOperationException("An invoice needs at least one line before it can be issued.");

        Status = InvoiceStatus.Issued;
    }

    public void MarkPaid(DateTimeOffset paidAt)
    {
        if (Status != InvoiceStatus.Issued)
            throw new InvalidOperationException("Only an issued invoice can be paid.");
        Status = InvoiceStatus.Paid;
        PaidAt = paidAt;
    }

    public void Void()
    {
        if (Status == InvoiceStatus.Paid)
            throw new InvalidOperationException("A paid invoice cannot be voided.");
        Status = InvoiceStatus.Void;
    }
}

public sealed class InvoiceLine
{
    private InvoiceLine() { } // EF Core

    internal InvoiceLine(Guid id, Guid invoiceId, string description, int quantity, long unitPriceMinor)
    {
        Id = id;
        InvoiceId = invoiceId;
        Description = description;
        Quantity = quantity;
        UnitPriceMinor = unitPriceMinor;
    }

    public Guid Id { get; private set; }
    public Guid InvoiceId { get; private set; }
    public string Description { get; private set; } = default!;
    public int Quantity { get; private set; }
    public long UnitPriceMinor { get; private set; }

    public Money LineTotal(string currency) => new(Quantity * UnitPriceMinor, currency);
}

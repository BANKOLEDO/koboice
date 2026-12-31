using Koboice.Domain;
using Xunit;

namespace Koboice.Tests;

public class InvoiceTests
{
    private static Invoice Draft()
    {
        var invoice = Invoice.Create(Guid.NewGuid(), "INV-001", "NGN", DateTimeOffset.UtcNow);
        invoice.AddLine("Consulting", 2, 50_000);
        return invoice;
    }

    [Fact]
    public void Total_sums_lines_in_kobo()
    {
        var invoice = Draft();
        invoice.AddLine("Hosting", 1, 12_500);

        Assert.Equal(112_500, invoice.Total.MinorUnits);
        Assert.Equal("NGN", invoice.Total.Currency);
    }

    [Fact]
    public void Draft_invoice_cannot_be_paid()
    {
        var invoice = Draft();

        Assert.Throws<InvalidOperationException>(() => invoice.MarkPaid(DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Issuing_without_lines_fails()
    {
        var invoice = Invoice.Create(Guid.NewGuid(), "INV-002", "NGN", DateTimeOffset.UtcNow);

        Assert.Throws<InvalidOperationException>(() => invoice.Issue());
    }

    [Fact]
    public void Issued_invoice_can_be_paid_once()
    {
        var invoice = Draft();
        invoice.Issue();
        invoice.MarkPaid(DateTimeOffset.UtcNow);

        Assert.Equal(InvoiceStatus.Paid, invoice.Status);
        Assert.Throws<InvalidOperationException>(() => invoice.MarkPaid(DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Paid_invoice_cannot_be_voided()
    {
        var invoice = Draft();
        invoice.Issue();
        invoice.MarkPaid(DateTimeOffset.UtcNow);

        Assert.Throws<InvalidOperationException>(() => invoice.Void());
    }

    [Fact]
    public void Issued_invoice_cannot_be_issued_again()
    {
        var invoice = Draft();
        invoice.Issue();

        Assert.Throws<InvalidOperationException>(() => invoice.Issue());
    }

    [Fact]
    public void Lines_cannot_be_added_after_issue()
    {
        var invoice = Draft();
        invoice.Issue();

        Assert.Throws<InvalidOperationException>(() => invoice.AddLine("Late", 1, 100));
    }

    [Fact]
    public void Void_invoice_cannot_be_paid()
    {
        var invoice = Draft();
        invoice.Issue();
        invoice.Void();

        Assert.Throws<InvalidOperationException>(() => invoice.MarkPaid(DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Void_invoice_cannot_be_issued()
    {
        var invoice = Draft();
        invoice.Void();

        Assert.Throws<InvalidOperationException>(() => invoice.Issue());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Quantity_must_be_positive(int quantity)
    {
        var invoice = Draft();

        Assert.Throws<ArgumentOutOfRangeException>(() => invoice.AddLine("Bad", quantity, 100));
    }

    [Fact]
    public void Unit_price_cannot_be_negative()
    {
        var invoice = Draft();

        Assert.Throws<ArgumentOutOfRangeException>(() => invoice.AddLine("Bad", 1, -1));
    }

    [Fact]
    public void Zero_price_line_is_allowed()
    {
        var invoice = Draft();
        invoice.AddLine("Free setup", 1, 0);

        Assert.Equal(100_000, invoice.Total.MinorUnits);
    }

    [Fact]
    public void Number_is_trimmed_and_currency_upper_cased()
    {
        var invoice = Invoice.Create(Guid.NewGuid(), "  INV-009  ", "ngn", DateTimeOffset.UtcNow);

        Assert.Equal("INV-009", invoice.Number);
        Assert.Equal("NGN", invoice.Currency);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Number_is_required(string number)
    {
        Assert.Throws<ArgumentException>(() =>
            Invoice.Create(Guid.NewGuid(), number, "NGN", DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Currency_is_required()
    {
        Assert.Throws<ArgumentException>(() =>
            Invoice.Create(Guid.NewGuid(), "INV-010", " ", DateTimeOffset.UtcNow));
    }

    [Fact]
    public void New_invoice_starts_as_draft_with_no_paid_at()
    {
        var invoice = Draft();

        Assert.Equal(InvoiceStatus.Draft, invoice.Status);
        Assert.Null(invoice.PaidAt);
    }

    [Fact]
    public void MarkPaid_records_payment_time()
    {
        var invoice = Draft();
        var paidAt = DateTimeOffset.UtcNow;
        invoice.Issue();
        invoice.MarkPaid(paidAt);

        Assert.Equal(paidAt, invoice.PaidAt);
    }

    [Fact]
    public void Money_rejects_mixed_currencies()
    {
        var ngn = new Money(100, "NGN");
        var usd = new Money(100, "USD");

        Assert.Throws<InvalidOperationException>(() => ngn.Add(usd));
    }

    [Fact]
    public void Money_multiply_scales_minor_units()
    {
        var money = new Money(250, "NGN").Multiply(4);

        Assert.Equal(1_000, money.MinorUnits);
        Assert.Equal("NGN", money.Currency);
    }

    [Fact]
    public void Line_total_is_quantity_times_unit_price()
    {
        var invoice = Draft();
        var line = invoice.Lines[0];

        Assert.Equal(100_000, line.LineTotal("NGN").MinorUnits);
    }
}

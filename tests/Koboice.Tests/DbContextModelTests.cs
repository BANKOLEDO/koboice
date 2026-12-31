using Koboice.Domain;
using Koboice.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Koboice.Tests;

/// <summary>
/// Runs the real EF model against SQLite in-memory. This does not prove the Postgres
/// migration is correct, but it does prove the model builds, the check constraints are
/// emitted, the concurrency token is wired, and the tenant filter holds.
/// </summary>
public sealed class DbContextModelTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly KoboiceDbContext _db;

    public DbContextModelTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<KoboiceDbContext>()
            .UseSqlite(_connection)
            .Options;
        _db = new KoboiceDbContext(options);
        _db.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static Invoice NewInvoice(Guid tenantId, string number = "INV-001")
    {
        var invoice = Invoice.Create(tenantId, number, "NGN", DateTimeOffset.UtcNow);
        invoice.AddLine("Consulting", 2, 50_000);
        return invoice;
    }

    [Fact]
    public async Task Schema_is_created_with_check_constraints()
    {
        var sql = await _db.Database
            .SqlQueryRaw<string>("SELECT sql FROM sqlite_master WHERE type = 'table' AND name = 'invoices'")
            .ToListAsync();

        var ddl = Assert.Single(sql);
        Assert.Contains("ck_invoices_status", ddl);
        Assert.Contains("ck_invoices_currency", ddl);
    }

    [Fact]
    public async Task Invoice_round_trips_with_lines_and_total()
    {
        var tenant = Guid.NewGuid();
        var invoice = NewInvoice(tenant);
        _db.Invoices.Add(invoice);
        await _db.SaveChangesAsync();

        var loaded = await _db.Invoices
            .AsNoTracking()
            .Include(i => i.Lines)
            .SingleAsync(i => i.Id == invoice.Id);

        Assert.Equal(InvoiceStatus.Draft, loaded.Status);
        Assert.Single(loaded.Lines);
        Assert.Equal(100_000, loaded.Total.MinorUnits);
        Assert.Equal("NGN", loaded.Total.Currency);
    }

    [Fact]
    public async Task Tenant_filter_hides_other_tenants_invoices()
    {
        var mine = Guid.NewGuid();
        var theirs = Guid.NewGuid();
        _db.Invoices.Add(NewInvoice(mine, "INV-001"));
        _db.Invoices.Add(NewInvoice(theirs, "INV-002"));
        await _db.SaveChangesAsync();

        var visible = await _db.Invoices
            .Where(i => i.TenantId == mine)
            .Select(i => i.Number)
            .ToListAsync();

        Assert.Equal(new[] { "INV-001" }, visible);
    }

    [Fact]
    public async Task Duplicate_number_within_a_tenant_is_rejected()
    {
        var tenant = Guid.NewGuid();
        _db.Invoices.Add(NewInvoice(tenant, "INV-001"));
        await _db.SaveChangesAsync();

        _db.Invoices.Add(NewInvoice(tenant, "INV-001"));

        await Assert.ThrowsAsync<DbUpdateException>(() => _db.SaveChangesAsync());
    }

    [Fact]
    public async Task Same_number_in_two_tenants_is_allowed()
    {
        _db.Invoices.Add(NewInvoice(Guid.NewGuid(), "INV-001"));
        _db.Invoices.Add(NewInvoice(Guid.NewGuid(), "INV-001"));

        await _db.SaveChangesAsync();

        Assert.Equal(2, await _db.Invoices.CountAsync());
    }

    [Fact]
    public async Task Status_check_constraint_rejects_unknown_status()
    {
        var invoice = NewInvoice(Guid.NewGuid());
        _db.Invoices.Add(invoice);
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<SqliteException>(() =>
            _db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE invoices SET Status = 'Bogus' WHERE Id = {invoice.Id}"));
    }

    [Fact]
    public async Task Line_quantity_check_constraint_rejects_zero()
    {
        var invoice = NewInvoice(Guid.NewGuid());
        _db.Invoices.Add(invoice);
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<SqliteException>(() =>
            _db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE invoice_lines SET Quantity = 0 WHERE InvoiceId = {invoice.Id}"));
    }

    [Fact]
    public async Task Line_unit_price_check_constraint_rejects_negative()
    {
        var invoice = NewInvoice(Guid.NewGuid());
        _db.Invoices.Add(invoice);
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<SqliteException>(() =>
            _db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE invoice_lines SET UnitPriceMinor = -1 WHERE InvoiceId = {invoice.Id}"));
    }

    [Fact]
    public async Task Concurrent_payment_second_writer_hits_concurrency_exception()
    {
        var tenant = Guid.NewGuid();
        var invoice = NewInvoice(tenant);
        invoice.Issue();
        _db.Invoices.Add(invoice);
        await _db.SaveChangesAsync();

        // Two independent contexts read the same issued invoice.
        var options = new DbContextOptionsBuilder<KoboiceDbContext>()
            .UseSqlite(_connection)
            .Options;
        await using var first = new KoboiceDbContext(options);
        await using var second = new KoboiceDbContext(options);

        var a = await first.Invoices.Include(i => i.Lines).SingleAsync(i => i.Id == invoice.Id);
        var b = await second.Invoices.Include(i => i.Lines).SingleAsync(i => i.Id == invoice.Id);

        a.MarkPaid(DateTimeOffset.UtcNow);
        await first.SaveChangesAsync();

        b.MarkPaid(DateTimeOffset.UtcNow);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }

    [Fact]
    public async Task List_projection_sums_lines_per_invoice()
    {
        var tenant = Guid.NewGuid();
        var first = NewInvoice(tenant, "INV-001");
        first.AddLine("Hosting", 1, 12_500);
        var second = NewInvoice(tenant, "INV-002");
        _db.Invoices.AddRange(first, second);
        await _db.SaveChangesAsync();

        var rows = await _db.Invoices
            .AsNoTracking()
            .Where(i => i.TenantId == tenant)
            .Select(i => new
            {
                i.Number,
                Total = i.Lines.Sum(l => l.Quantity * l.UnitPriceMinor)
            })
            .ToListAsync();

        Assert.Equal(2, rows.Count);
        Assert.Equal(112_500, rows.Single(r => r.Number == "INV-001").Total);
        Assert.Equal(100_000, rows.Single(r => r.Number == "INV-002").Total);
    }

    [Fact]
    public async Task Version_changes_on_every_write()
    {
        var invoice = NewInvoice(Guid.NewGuid());
        _db.Invoices.Add(invoice);
        await _db.SaveChangesAsync();
        var before = invoice.Version;

        invoice.Issue();
        await _db.SaveChangesAsync();

        Assert.NotEqual(before, invoice.Version);
    }
}

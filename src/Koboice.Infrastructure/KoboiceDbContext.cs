using Koboice.Domain;
using Microsoft.EntityFrameworkCore;

namespace Koboice.Infrastructure;

public sealed class KoboiceDbContext(DbContextOptions<KoboiceDbContext> options) : DbContext(options)
{
    public DbSet<Invoice> Invoices => Set<Invoice>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var invoice = modelBuilder.Entity<Invoice>();
        invoice.ToTable("invoices");
        invoice.HasKey(i => i.Id);
        invoice.Property(i => i.Number).HasMaxLength(64).IsRequired();
        invoice.Property(i => i.Currency).HasMaxLength(3).IsRequired();
        invoice.Property(i => i.Status).HasConversion<string>().HasMaxLength(16);
        invoice.ToTable(t =>
        {
            t.HasCheckConstraint("ck_invoices_status", "\"Status\" IN ('Draft','Issued','Paid','Void')");
            t.HasCheckConstraint("ck_invoices_currency", "char_length(\"Currency\") = 3");
        });
        invoice.Property(i => i.Version).IsConcurrencyToken();
        invoice.HasIndex(i => new { i.TenantId, i.Number }).IsUnique();
        invoice.HasMany(i => i.Lines).WithOne().HasForeignKey(l => l.InvoiceId).OnDelete(DeleteBehavior.Cascade);
        invoice.Metadata.FindNavigation(nameof(Invoice.Lines))!
            .SetPropertyAccessMode(PropertyAccessMode.Field);

        var line = modelBuilder.Entity<InvoiceLine>();
        line.ToTable("invoice_lines");
        line.HasKey(l => l.Id);
        line.Property(l => l.Description).HasMaxLength(512).IsRequired();
        line.ToTable(t =>
        {
            t.HasCheckConstraint("ck_invoice_lines_quantity", "\"Quantity\" > 0");
            t.HasCheckConstraint("ck_invoice_lines_unit_price", "\"UnitPriceMinor\" >= 0");
        });
        line.Ignore(l => l.LineTotal);
    }
}

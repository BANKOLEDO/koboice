using System.Security.Claims;
using Koboice.Api;
using Koboice.Domain;
using Koboice.Infrastructure;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Koboice.Api.Endpoints;

public static class InvoiceEndpoints
{
    public static IEndpointRouteBuilder MapInvoiceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/invoices").RequireAuthorization();

        group.MapGet("/", List);
        group.MapGet("/{id:guid}", Get);
        group.MapPost("/", Create);
        group.MapPost("/{id:guid}/issue", Issue);
        group.MapPost("/{id:guid}/pay", Pay);

        return app;
    }

    private static async Task<Results<Ok<IReadOnlyList<InvoiceSummaryResponse>>, UnauthorizedHttpResult>> List(
        KoboiceDbContext db, ClaimsPrincipal user, CancellationToken ct)
    {
        if (user.TryGetTenantId() is not { } tenantId) return TypedResults.Unauthorized();

        var invoices = await db.Invoices
            .AsNoTracking()
            .Where(i => i.TenantId == tenantId)
            .OrderByDescending(i => i.IssuedAt)
            .Select(i => new InvoiceSummaryResponse(
                i.Id, i.Number, i.Currency, i.Status.ToString(),
                i.Lines.Sum(l => l.Quantity * l.UnitPriceMinor), i.IssuedAt, i.PaidAt))
            .ToListAsync(ct);

        return TypedResults.Ok<IReadOnlyList<InvoiceSummaryResponse>>(invoices);
    }

    private static async Task<Results<Ok<InvoiceResponse>, NotFound, UnauthorizedHttpResult>> Get(
        Guid id, KoboiceDbContext db, ClaimsPrincipal user, CancellationToken ct)
    {
        if (user.TryGetTenantId() is not { } tenantId) return TypedResults.Unauthorized();

        var invoice = await db.Invoices
            .AsNoTracking()
            .Include(i => i.Lines)
            .FirstOrDefaultAsync(i => i.Id == id && i.TenantId == tenantId, ct);

        return invoice is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(ToResponse(invoice));
    }

    private static async Task<Results<Created<InvoiceResponse>, BadRequest<string>, UnauthorizedHttpResult>> Create(
        CreateInvoiceRequest request, KoboiceDbContext db, ClaimsPrincipal user, CancellationToken ct)
    {
        if (user.TryGetTenantId() is not { } tenantId) return TypedResults.Unauthorized();

        if (string.IsNullOrWhiteSpace(request.Number))
            return TypedResults.BadRequest("Invoice number is required.");
        if (request.Lines is null || request.Lines.Count == 0)
            return TypedResults.BadRequest("At least one line is required.");

        var currency = request.Currency ?? "NGN";
        if (currency.Trim().Length != 3)
            return TypedResults.BadRequest("Currency must be a 3-letter ISO-4217 code.");

        var invoice = Invoice.Create(tenantId, request.Number, currency, DateTimeOffset.UtcNow);

        foreach (var line in request.Lines)
        {
            if (string.IsNullOrWhiteSpace(line.Description))
                return TypedResults.BadRequest("Line description is required.");
            if (line.Quantity <= 0)
                return TypedResults.BadRequest("Line quantity must be greater than zero.");
            if (line.UnitPriceMinor < 0)
                return TypedResults.BadRequest("Line unit price cannot be negative.");

            invoice.AddLine(line.Description.Trim(), line.Quantity, line.UnitPriceMinor);
        }

        db.Invoices.Add(invoice);
        await db.SaveChangesAsync(ct);

        return TypedResults.Created($"/api/invoices/{invoice.Id}", ToResponse(invoice));
    }

    private static async Task<Results<Ok<InvoiceResponse>, NotFound, Conflict, UnauthorizedHttpResult>> Issue(
        Guid id, KoboiceDbContext db, ClaimsPrincipal user, CancellationToken ct)
    {
        if (user.TryGetTenantId() is not { } tenantId) return TypedResults.Unauthorized();

        var invoice = await db.Invoices
            .Include(i => i.Lines)
            .FirstOrDefaultAsync(i => i.Id == id && i.TenantId == tenantId, ct);

        if (invoice is null) return TypedResults.NotFound();

        try
        {
            invoice.Issue();
            await db.SaveChangesAsync(ct);
            return TypedResults.Ok(ToResponse(invoice));
        }
        catch (InvalidOperationException)
        {
            return TypedResults.Conflict();
        }
        catch (DbUpdateConcurrencyException)
        {
            return TypedResults.Conflict();
        }
    }

    private static async Task<Results<Ok<InvoiceResponse>, NotFound, Conflict, UnauthorizedHttpResult>> Pay(
        Guid id, KoboiceDbContext db, ClaimsPrincipal user, CancellationToken ct)
    {
        if (user.TryGetTenantId() is not { } tenantId) return TypedResults.Unauthorized();

        var invoice = await db.Invoices
            .Include(i => i.Lines)
            .FirstOrDefaultAsync(i => i.Id == id && i.TenantId == tenantId, ct);

        if (invoice is null) return TypedResults.NotFound();

        try
        {
            invoice.MarkPaid(DateTimeOffset.UtcNow);
            await db.SaveChangesAsync(ct);
            return TypedResults.Ok(ToResponse(invoice));
        }
        catch (InvalidOperationException)
        {
            return TypedResults.Conflict();
        }
        catch (DbUpdateConcurrencyException)
        {
            return TypedResults.Conflict();
        }
    }

    private static InvoiceResponse ToResponse(Invoice invoice) => new(
        invoice.Id,
        invoice.Number,
        invoice.Currency,
        invoice.Status.ToString(),
        invoice.Total.MinorUnits,
        invoice.IssuedAt,
        invoice.PaidAt,
        invoice.Lines.Select(l => new InvoiceLineResponse(
            l.Description, l.Quantity, l.UnitPriceMinor)).ToList());
}

public sealed record CreateInvoiceRequest(
    string Number,
    string? Currency,
    IReadOnlyList<CreateInvoiceLineRequest> Lines);

public sealed record CreateInvoiceLineRequest(string Description, int Quantity, long UnitPriceMinor);

/// <summary>List view: no lines, totals only.</summary>
public sealed record InvoiceSummaryResponse(
    Guid Id,
    string Number,
    string Currency,
    string Status,
    long TotalMinor,
    DateTimeOffset IssuedAt,
    DateTimeOffset? PaidAt);

/// <summary>Detail view: always carries its lines.</summary>
public sealed record InvoiceResponse(
    Guid Id,
    string Number,
    string Currency,
    string Status,
    long TotalMinor,
    DateTimeOffset IssuedAt,
    DateTimeOffset? PaidAt,
    IReadOnlyList<InvoiceLineResponse> Lines);

public sealed record InvoiceLineResponse(string Description, int Quantity, long UnitPriceMinor);

using Application.Uploads;
using Application.Vendors;

namespace Backend.Endpoints;

public sealed record AddVendorRequest(string? Name, bool Issue1099, string? TaxIdType, string? TaxId);
public sealed record EditVendorRequest(string? Name, bool Issue1099);
public sealed record ReplaceTaxIdRequest(string? TaxIdType, string? TaxId);

/// <summary>Vendor routes. A response never holds a full tax ID.</summary>
public sealed class VendorEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<VendorUseCases>();
    }

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/vendors", async (VendorUseCases vendors, CancellationToken ct) =>
            Results.Ok(new { vendors = (await vendors.ListAsync(ct)).Select(Row) }));

        app.MapPost("/api/vendors", async (AddVendorRequest request, VendorUseCases vendors, CancellationToken ct) =>
            await WriteAsync(() => vendors.AddAsync(request.Name, request.Issue1099, request.TaxIdType, request.TaxId, ct)));

        app.MapPut("/api/vendors/{id:guid}", async (Guid id, EditVendorRequest request, VendorUseCases vendors, CancellationToken ct) =>
            await WriteAsync(() => vendors.EditAsync(id, request.Name, request.Issue1099, ct)));

        app.MapPut("/api/vendors/{id:guid}/tax-id", async (Guid id, ReplaceTaxIdRequest request, VendorUseCases vendors, CancellationToken ct) =>
            await WriteAsync(() => vendors.ReplaceTaxIdAsync(id, request.TaxIdType, request.TaxId, ct)));
    }

    private static async Task<IResult> WriteAsync(Func<Task<VendorRow>> action)
    {
        try
        {
            return Results.Ok(Row(await action()));
        }
        catch (VendorDuplicateException ex)
        {
            return Results.Conflict(new { error = ex.Message });
        }
        catch (VendorNotFoundException ex)
        {
            return Results.NotFound(new { error = ex.Message });
        }
        catch (VendorInputException ex)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
        catch (VaultException ex)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
    }

    private static object Row(VendorRow row) => new
    {
        id = row.Id,
        name = row.Name,
        issue1099 = row.Issue1099,
        taxIdType = row.TaxIdType,
        taxIdLastFour = row.TaxIdLastFour,
    };
}

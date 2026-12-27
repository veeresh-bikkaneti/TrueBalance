using Application.Interfaces;
using Application.Reports;
using Domain.Entities;
using Domain.Enums;

namespace Backend.Endpoints;

public sealed record CostOfGoodsRequest(
    InventoryMethod? Method, bool? MethodChanged, decimal OpeningInventory, decimal Labor, decimal Materials,
    decimal OtherCosts, decimal ClosingInventory);

/// <summary>TD-084: Schedule C Part III, read and saved per tax year. Nothing here posts to the books.</summary>
public sealed class CostOfGoodsEndpoints : IEndpointModule
{
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<GetCostOfGoods>();
        services.AddScoped<SaveCostOfGoods>();
    }

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/reports/cost-of-goods", async (int year, GetCostOfGoods useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, () => useCase.HandleAsync(year, ct))).WithName("GetCostOfGoods");

        app.MapPut("/api/reports/cost-of-goods", async (int year, CostOfGoodsRequest request, SaveCostOfGoods useCase, IPiiMasker masker, CancellationToken ct)
            => await ApiErrors.RunAsync(masker, async () =>
            {
                await useCase.HandleAsync(new CostOfGoodsAnswers
                {
                    TaxYear = year, Method = request.Method, MethodChanged = request.MethodChanged,
                    OpeningInventory = request.OpeningInventory, Labor = request.Labor, Materials = request.Materials,
                    OtherCosts = request.OtherCosts, ClosingInventory = request.ClosingInventory,
                }, ct);
                return new { saved = year };
            })).WithName("SaveCostOfGoods");
    }
}

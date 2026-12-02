namespace Application.Interfaces;

/// <summary>How many accounts the chart of accounts holds.</summary>
public interface IChartAccountCounter
{
    Task<int> CountAsync(CancellationToken cancellationToken = default);
}

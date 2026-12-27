namespace Application.Charts;

public sealed class ChartSeedFile
{
    public string Kind { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public List<SeedAccount> Accounts { get; set; } = new();
}

public sealed class SeedAccount
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public string? Kind { get; set; }
    public string? TaxLineId { get; set; }
    public bool IsMeals { get; set; }
    /// <summary>Takes the next free code when a person's own account already holds this one.</summary>
    public bool Movable { get; set; }
    public string? Description { get; set; }
}

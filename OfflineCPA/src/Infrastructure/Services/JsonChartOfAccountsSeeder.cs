using System.Globalization;
using System.Text.Json;
using Application.Charts;
using Application.Interfaces;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Services;

public class JsonChartOfAccountsSeeder : IChartOfAccountsSeeder
{
    private static readonly string[] Kinds = { "household", "sole-proprietor", "s-corporation" };

    // Seed files are camelCase; JsonSerializerDefaults.Web matches them to the PascalCase model.
    private static readonly JsonSerializerOptions SeedSerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly OfflineCPADbContext _db;

    private readonly ITaxMapCatalog _maps;

    public JsonChartOfAccountsSeeder(OfflineCPADbContext db, ITaxMapCatalog maps)
    {
        _db = db;
        _maps = maps;
    }

    public IReadOnlyList<string> SupportedKinds => Kinds;

    public async Task<ChartSeedFile> LoadAsync(string kind, CancellationToken cancellationToken = default)
    {
        var normalized = NormalizeKind(kind);
        var path = Path.Combine(ContentFolder.Root, "Seed", $"{normalized}.json");
        return await LoadFileAsync(path, cancellationToken);
    }

    public static async Task<ChartSeedFile> LoadFileAsync(string path, CancellationToken cancellationToken = default)
    {
        await using var stream = File.OpenRead(path);
        var seed = await JsonSerializer.DeserializeAsync<ChartSeedFile>(stream, SeedSerializerOptions, cancellationToken)
            ?? throw new InvalidOperationException($"Seed file '{path}' is empty.");
        return seed;
    }

    public async Task<int> SeedAsync(string kind, int? taxYear = null, CancellationToken cancellationToken = default)
    {
        return await SeedAsync(await LoadAsync(kind, cancellationToken), taxYear, cancellationToken);
    }

    public async Task<int> SeedAsync(ChartSeedFile seed, CancellationToken cancellationToken = default)
    {
        return await SeedAsync(seed, null, cancellationToken);
    }

    private async Task<int> SeedAsync(ChartSeedFile seed, int? taxYear, CancellationToken cancellationToken)
    {
        var chart = NormalizeKind(seed.Kind);
        var settings = await _db.BookSettings.SingleOrDefaultAsync(cancellationToken);
        // The year is checked before anything is written, so a refused year changes nothing.
        var year = ResolveYear(chart, settings, taxYear);
        var map = _maps.Find(chart, year);
        var existing = (await _db.Accounts.ToListAsync(cancellationToken)).ToDictionary(a => a.Code);

        var added = 0;
        foreach (var seedAccount in seed.Accounts)
        {
            var code = seedAccount.Code;
            if (existing.TryGetValue(code, out var held))
            {
                CatchUp(chart, held, seedAccount);
                // A movable account takes the next free code when a person's own account holds this one.
                if (!seedAccount.Movable) continue;
                while (existing.ContainsKey(code))
                    code = (int.Parse(code, CultureInfo.InvariantCulture) + 1).ToString(CultureInfo.InvariantCulture);
            }
            // A name the books already use, the user's or ours, never gets a second account.
            if (existing.Values.Any(a => string.Equals(a.Name, seedAccount.Name, StringComparison.OrdinalIgnoreCase))) continue;

            if (!Enum.TryParse<AccountType>(seedAccount.Type, out var accountType))
            {
                throw new InvalidOperationException($"Seed account '{seedAccount.Code}' has invalid type '{seedAccount.Type}'.");
            }

            AccountKind? accountKind = null;
            if (!string.IsNullOrWhiteSpace(seedAccount.Kind))
            {
                if (!Enum.TryParse<AccountKind>(seedAccount.Kind, ignoreCase: true, out var parsedKind))
                {
                    throw new InvalidOperationException($"Seed account '{seedAccount.Code}' has invalid kind '{seedAccount.Kind}'.");
                }
                accountKind = parsedKind;
            }

            if (seedAccount.TaxLineId is not null && !map.LineIds.Contains(seedAccount.TaxLineId))
            {
                throw new InvalidOperationException($"Seed account '{seedAccount.Code}' has unknown tax line '{seedAccount.TaxLineId}'.");
            }

            var account = new Account
            {
                Code = code,
                Name = seedAccount.Name,
                Type = accountType,
                Kind = accountKind,
                TaxLineId = seedAccount.TaxLineId,
                IsMeals = seedAccount.IsMeals,
                Description = seedAccount.Description
            };
            _db.Accounts.Add(account);
            existing.Add(account.Code, account);
            added++;
        }

        if (settings is null)
        {
            _db.BookSettings.Add(new BookSettings { Chart = chart, TaxYear = year });
        }

        await _db.SaveChangesAsync(cancellationToken);
        return added;
    }

    /// <summary>
    /// What an older book's built-in account is missing. Only an account still under its seeded name
    /// is touched, so a person's own account on the same code is left alone.
    /// </summary>
    private static void CatchUp(string chart, Account held, SeedAccount seed)
    {
        if (held.Name != seed.Name) return;
        // BG-125: a seeded account that had no line gets the one chosen since. A line a person chose stays.
        if (held.TaxLineId == "1120S-NONE") held.TaxLineId = seed.TaxLineId;
        // S corporation books were seeded with no kinds. A kind a person set, even "not sure", stays.
        if (chart == "s-corporation" && held.Kind is null && Enum.TryParse<AccountKind>(seed.Kind, ignoreCase: true, out var kind))
            held.Kind = kind;
    }

    /// <summary>
    /// Books keep their first chart and year. A second chart uses the year asked for, or its latest map.
    /// Errors are plain words, and nothing is written when one is raised.
    /// </summary>
    private int ResolveYear(string chart, BookSettings? settings, int? requested)
    {
        if (settings is not null && settings.Chart == chart)
        {
            if (requested is not null && requested.Value != settings.TaxYear)
            {
                throw new ArgumentException($"These books are already set up for tax year {settings.TaxYear}.");
            }

            return settings.TaxYear;
        }

        if (requested is null)
        {
            return _maps.LatestYear(chart);
        }

        var years = _maps.YearsFor(chart);
        if (!years.Contains(requested.Value))
        {
            var choices = years.Count == 0 ? "none" : string.Join(", ", years);
            throw new ArgumentException($"There is no tax-form map for this kind in {requested.Value}. Years with a map: {choices}.");
        }

        return requested.Value;
    }

    private static string NormalizeKind(string kind)
    {
        var normalized = kind.Trim().ToLowerInvariant();
        if (!Kinds.Contains(normalized))
        {
            throw new ArgumentException($"Unknown books kind '{kind}'. Supported kinds: {string.Join(", ", Kinds)}.", nameof(kind));
        }

        return normalized;
    }
}

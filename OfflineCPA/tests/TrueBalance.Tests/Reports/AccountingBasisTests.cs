using System.Net;
using System.Net.Http.Json;
using Application.Charts;
using Application.Interfaces;
using Backend.Endpoints;
using Domain.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Pii;

namespace TrueBalance.Tests.Reports;

/// <summary>The cash or accrual label is saved, checked, and read back. It is a label only.</summary>
public sealed class AccountingBasisTests
{
    private sealed class MemorySettings(BookSettings? book) : IBookSettingsStore
    {
        public BookSettings? Book { get; private set; } = book;

        public Task<BookSettings?> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(Book);

        public Task SaveAsync(BookSettings settings, CancellationToken cancellationToken = default)
        {
            Book = settings;
            return Task.CompletedTask;
        }
    }

    private sealed class NoSeeder : IChartOfAccountsSeeder
    {
        public IReadOnlyList<string> SupportedKinds { get; } = Array.Empty<string>();

        public Task<ChartSeedFile> LoadAsync(string kind, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<int> SeedAsync(string kind, int? taxYear = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(0);
    }

    private static async Task<(WebApplication App, MemorySettings Store)> HostAsync(BookSettings? book)
    {
        var store = new MemorySettings(book);
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<IBookSettingsStore>(store);
        builder.Services.AddSingleton<IChartOfAccountsSeeder>(new NoSeeder());
        builder.Services.AddSingleton<IPiiMasker>(new MaskingPiiMasker());
        var app = builder.Build();
        new BookEndpoints().Map(app);
        await app.StartAsync();
        return (app, store);
    }

    [Fact]
    public async Task Accrual_is_saved_and_a_new_book_starts_on_cash()
    {
        var book = new BookSettings { Chart = "s-corporation", TaxYear = 2026 };
        Assert.Equal("cash", book.AccountingBasis);
        var (app, store) = await HostAsync(book);
        await using var _ = app;

        var response = await app.GetTestClient().PutAsJsonAsync("/api/books/basis", new { basis = " Accrual " });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("accrual", store.Book!.AccountingBasis);
    }

    [Theory]
    [InlineData("monthly")]
    [InlineData("")]
    public async Task Anything_but_cash_or_accrual_is_refused_and_nothing_changes(string basis)
    {
        var (app, store) = await HostAsync(new BookSettings { Chart = "s-corporation", TaxYear = 2026 });
        await using var _ = app;

        var response = await app.GetTestClient().PutAsJsonAsync("/api/books/basis", new { basis });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("cash", store.Book!.AccountingBasis);
    }

    [Fact]
    public async Task Setting_the_basis_before_the_books_exist_is_a_conflict()
    {
        var (app, _) = await HostAsync(null);
        await using var _ = app;

        var response = await app.GetTestClient().PutAsJsonAsync("/api/books/basis", new { basis = "cash" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }
}

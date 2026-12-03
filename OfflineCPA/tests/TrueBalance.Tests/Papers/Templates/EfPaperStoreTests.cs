using Application.Papers;
using Application.Papers.Ports;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Data;
using Infrastructure.Papers.Templates;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrueBalance.Tests.Sqlite;

namespace TrueBalance.Tests.Papers.Templates;

public sealed class EfPaperStoreTests : SqliteStoreTestBase
{
    private static PaperTemplate StatementTemplate(string name, string? fingerprint = null) =>
        new()
        {
            Name = name,
            KindId = "statement",
            Format = PaperFormat.Csv,
            LayoutFingerprint = fingerprint,
            FieldMapJson = FieldMapEntry.ToJson(new Dictionary<string, FieldMapEntry?>
            {
                ["date"] = new FieldMapEntry(Header: "Date"),
                ["amount"] = new FieldMapEntry(Header: "Amount")
            }),
            OptionsJson = new PaperOptions(null, "Signed", false, null, null, "FromAccountType").ToJson(),
            LayoutConfirmed = true
        };

    [Fact]
    public async Task Template_store_crud_and_find_by_fingerprint()
    {
        using var provider = Provider();
        using var scope = new Scope(provider);
        var store = new EfPaperTemplateStore(scope.Db);
        var fingerprint = PapersFingerprint.Compute(PaperFormat.Csv,
            ["Date", "Description", "Amount", "Balance"]);
        var template = StatementTemplate("Fake Bank statement", fingerprint);

        await store.AddAsync(template);
        await store.SaveChangesAsync();

        Assert.Equal(template.Id, (await store.FindAsync(template.Id))!.Id);
        Assert.Equal(template.Id,
            (await store.FindByFingerprintAsync("statement", PaperFormat.Csv, fingerprint))!.Id);
        Assert.Null(await store.FindByFingerprintAsync("statement", PaperFormat.Csv, "no-such-fingerprint"));
        Assert.Null(await store.FindByFingerprintAsync("receipt", PaperFormat.Csv, fingerprint));
        Assert.Single(await store.ListByKindAsync("statement"));
        Assert.Empty(await store.ListByKindAsync("receipt"));

        await store.DeleteAsync(template.Id);
        await store.SaveChangesAsync();

        Assert.Null(await store.FindAsync(template.Id));
        Assert.Empty(await store.ListByKindAsync("statement"));
    }

    [Fact]
    public async Task Paper_store_add_find_and_list()
    {
        using var provider = Provider();
        using var scope = new Scope(provider);
        var store = new EfPaperStore(scope.Db);
        var paper = new PaperRecord
        {
            Id = Guid.NewGuid(),
            FileName = "fake-statement.csv",
            Format = PaperFormat.Csv,
            Status = "Needs you",
            CreatedUtc = new DateTime(2026, 6, 15, 12, 0, 0, DateTimeKind.Utc)
        };

        await store.AddAsync(paper);
        await store.SaveChangesAsync();

        Assert.Equal(paper.Id, (await store.FindAsync(paper.Id))!.Id);
        var list = await store.ListAsync();
        Assert.Single(list);
        Assert.Equal(paper.Id, list[0].Id);
    }

    [Fact]
    public void TemplatesModule_registers_both_stores_scoped()
    {
        var services = new ServiceCollection();
        services.AddDbContext<OfflineCPADbContext>(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString("N")));
        new TemplatesModule().Register(services);

        using var sp = services.BuildServiceProvider();
        using var scope = sp.CreateScope();

        Assert.IsType<EfPaperTemplateStore>(scope.ServiceProvider.GetRequiredService<IPaperTemplateStore>());
        Assert.IsType<EfPaperStore>(scope.ServiceProvider.GetRequiredService<IPaperStore>());
    }
}

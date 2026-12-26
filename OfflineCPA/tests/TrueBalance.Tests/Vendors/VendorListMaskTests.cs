using Application.Interfaces;
using Application.Vendors;
using Domain.Entities;
using TrueBalance.Tests.Pii;

namespace TrueBalance.Tests.Vendors;

/// <summary>
/// The vendor list, the edit result, and a stored clear name all show a person as
/// [NAME fp:...]. The business name stays readable. Fails on 9e71b8f.
/// </summary>
public sealed class VendorListMaskTests
{
    [Fact]
    public async Task Vendor_list_shows_a_person_token_and_keeps_the_business_name()
    {
        var store = new FakeVendorStore();
        var use = new VendorUseCases(store, new MaskingPiiMasker(), new UnusedCipher(), new FixedSettings("Northwind Studio"));

        var added = await use.AddAsync("Sam Rivera", false, null, null);
        await use.AddAsync("Northwind Studio", false, null, null);
        store.Vendors.Add(new Vendor { Id = Guid.NewGuid(), Name = "Alex Kim" });

        var rows = await use.ListAsync();
        var body = string.Join('\n', rows.Select(row => row.Name));

        Assert.Contains("[NAME", added.Name, StringComparison.Ordinal);
        Assert.Contains("fp:", added.Name, StringComparison.Ordinal);
        Assert.DoesNotContain("Sam Rivera", added.Name, StringComparison.Ordinal);
        Assert.DoesNotContain("Sam Rivera", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Alex Kim", body, StringComparison.Ordinal);
        Assert.Contains("Northwind Studio", body, StringComparison.Ordinal);
        Assert.Equal(2, rows.Count(row => row.Name.Contains("[NAME", StringComparison.Ordinal) && row.Name.Contains("fp:", StringComparison.Ordinal)));

        var legacy = store.Vendors.Single(vendor => vendor.Name == "Alex Kim");
        var edited = await use.EditAsync(legacy.Id, "Jamie Cole", false);
        Assert.Contains("[NAME", edited.Name, StringComparison.Ordinal);
        Assert.Contains("fp:", edited.Name, StringComparison.Ordinal);
        Assert.DoesNotContain("Jamie Cole", edited.Name, StringComparison.Ordinal);
        Assert.DoesNotContain("Jamie Cole", store.Vendors.Single(vendor => vendor.Id == legacy.Id).Name, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Bravo Corp", true)]
    [InlineData("Harbor Supply, Inc.", true)]
    [InlineData("Quill & Finch LLC", true)]
    [InlineData("Sam Rivera", false)]
    public async Task A_company_name_stays_readable_and_a_person_stays_a_token(string name, bool readable)
    {
        var use = new VendorUseCases(new FakeVendorStore(), new MaskingPiiMasker(), new UnusedCipher(), new FixedSettings("Northwind Studio"));

        var added = await use.AddAsync(name, false, null, null);

        Assert.Equal(readable, added.Name == name);
    }

    private sealed class FixedSettings(string business) : IBookSettingsStore
    {
        public Task<BookSettings?> GetAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<BookSettings?>(new BookSettings { Chart = "sole-proprietor", TaxYear = 2026, BusinessName = business });
    }

    private sealed class UnusedCipher : ISecretCipher
    {
        public byte[] Seal(Guid associatedId, byte[] plaintext) => plaintext;

        public byte[] Open(Guid associatedId, byte[] sealedBytes) => sealedBytes;
    }
}

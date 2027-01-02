namespace TrueBalance.Tests.Hosting;

public class HarnessGuardTests
{
    private static readonly string Real = Path.Combine(Path.GetFullPath("fake-local-appdata"), "TrueBalance");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("relative-folder")]
    public void Refuses_unset_empty_or_relative(string? value) =>
        Assert.NotNull(HarnessGuard.Refusal(value, Real));

    [Fact]
    public void Refuses_the_real_folder_and_anything_inside_it()
    {
        Assert.NotNull(HarnessGuard.Refusal(Real, Real));
        Assert.NotNull(HarnessGuard.Refusal(Real.ToUpperInvariant() + Path.DirectorySeparatorChar, Real));
        Assert.NotNull(HarnessGuard.Refusal(Path.Combine(Real, "qa"), Real));
        Assert.NotNull(HarnessGuard.Refusal(Path.Combine(Real, "qa", "..", "logs"), Real));
    }

    [Fact]
    public void Allows_a_folder_elsewhere_even_with_a_similar_name() =>
        Assert.Null(HarnessGuard.Refusal(Real + "-QA", Real));
}

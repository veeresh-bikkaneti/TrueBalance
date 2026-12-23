using Application.Interfaces;
using Infrastructure.Options;
using Infrastructure.Pii;
using Infrastructure.Pii.Detectors;
using Microsoft.Extensions.Options;
using TrueBalance.Tests.Pii.Fixtures;

namespace TrueBalance.Tests.Pii;

/// <summary>
/// A mask call that happens while names are loading must not load names again.
/// The CI host died in that loop: log line, mask, name load, SQL log, mask.
/// </summary>
public sealed class MaskerReentryTests
{
    [Fact]
    public void Mask_during_name_load_calls_current_once()
    {
        var names = new ReenteringNames();
        var masker = new PiiMasker(
            Options.Create(new PiiOptions { FingerprintKey = FakePii.TestKeyBase64 }),
            PiiDetectors.All(),
            names);
        names.Masker = masker;

        var masked = masker.Mask("Pay to Sam Rivera");

        Assert.Equal(1, names.Calls);
        Assert.Contains("[NAME", masked, StringComparison.Ordinal);
        Assert.DoesNotContain("Sam Rivera", masked, StringComparison.Ordinal);

        var later = masker.Mask("Thanks Sam Rivera");
        Assert.Equal(2, names.Calls);
        Assert.DoesNotContain("Sam Rivera", later, StringComparison.Ordinal);
        Assert.Contains("[NAME", later, StringComparison.Ordinal);
    }

    private sealed class ReenteringNames : IKnownPersonNames
    {
        private int _depth;

        public PiiMasker Masker { get; set; } = null!;

        public int Calls { get; private set; }

        public IReadOnlyList<string> Current()
        {
            Calls++;
            if (_depth > 0)
            {
                throw new InvalidOperationException("re-entered");
            }

            _depth++;
            try
            {
                _ = Masker.Mask("note");
                return ["Sam Rivera"];
            }
            finally
            {
                _depth--;
            }
        }
    }
}

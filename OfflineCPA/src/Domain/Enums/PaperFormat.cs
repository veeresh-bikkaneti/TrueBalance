using System.Text.Json.Serialization;

namespace Domain.Enums;

/// <summary>The file format a paper was read from. Readers pick one by extension and first bytes.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PaperFormat>))]
public enum PaperFormat
{
    Pdf,
    Word,
    Html,
    Text,
    Csv,
    Ofx
}

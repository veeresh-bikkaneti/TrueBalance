namespace Infrastructure.Options;

/// <summary>Where export files are written. BG-149: the backend writes every export itself.</summary>
public sealed class ExportOptions
{
    public const string SectionName = "Exports";

    /// <summary>Folder for export files. Defaults to Documents\TrueBalance\Exports.</summary>
    public string Directory { get; set; } =
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "TrueBalance",
            "Exports");
}

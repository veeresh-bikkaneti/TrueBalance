namespace Domain.Entities;

/// <summary>Origin is the record that put the money in the books; a tag only points at it.</summary>
public enum LinkRole
{
    Origin,
    Tag
}

/// <summary>Ties one feature record to one posted entry, so the same money is never posted twice.</summary>
public class BookLink
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Source { get; set; } = string.Empty;
    public Guid SourceId { get; set; }
    public Guid EntryId { get; set; }
    /// <summary>The entry that moved the money between categories. EntryId stays the deposit.</summary>
    public Guid? ReclassEntryId { get; set; }
    public LinkRole Role { get; set; }
    /// <summary>True when this record posted EntryId, so removing it reverses the entry.</summary>
    public bool PostedHere { get; set; }
    public DateTime CreatedUtc { get; set; }
}

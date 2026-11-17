namespace MSGSharedData.Domain.Entities.NonPersistent.ADB;

public class ADBSource
{
    public int Id { get; set; }
    public string SourceRef { get; set; } = string.Empty;
    public int SourceDate { get; set; }
    public int SourceDateTo { get; set; }
    public string SourceDateStr { get; set; } = string.Empty;
    public string SourceDateStrTo { get; set; } = string.Empty;
    public string SourceDescription { get; set; } = string.Empty;
    public string OriginalLocation { get; set; } = string.Empty;
    public bool IsCopyHeld { get; set; }
    public bool IsViewed { get; set; }
    public bool IsThackrayFound { get; set; }
    public DateTime DateAdded { get; set; }
    public int UserId { get; set; }
    public string SourceNotes { get; set; } = string.Empty;
    public int SourceFileCount { get; set; }
}
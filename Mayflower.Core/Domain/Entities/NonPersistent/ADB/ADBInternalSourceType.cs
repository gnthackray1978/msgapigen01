namespace MSGSharedData.Domain.Entities.NonPersistent.ADB;

public class ADBInternalSourceType
{
    public int Id { get; set; }
    public string SourceTypeDesc { get; set; } = string.Empty;
    public string SourceDateAdded { get; set; } = string.Empty;
}
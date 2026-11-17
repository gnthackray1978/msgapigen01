namespace MSGSharedData.Domain.Entities.NonPersistent.ADB;

public class ADBRecSource
{
    public int Id { get; set; }
    public string RecordTypeName { get; set; } = string.Empty;
    public string RecordTypeDescription { get; set; } = string.Empty;
}
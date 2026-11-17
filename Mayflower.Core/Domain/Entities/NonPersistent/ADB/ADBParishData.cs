namespace MSGSharedData.Domain.Entities.NonPersistent.ADB;

public class ADBParishData
{
    public int Id { get; set; }
    public int ParishId { get; set; }
    public string ParishDataString { get; set; } = string.Empty;

}
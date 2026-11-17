namespace MSGSharedData.Domain.Entities.NonPersistent.ADB;

public class ADBParish
{
    public int Id { get; set; }
    public string ParishName { get; set; } = string.Empty;
    public string ParishRegistersDeposited { get; set; } = string.Empty;
    public string ParishNotes { get; set; } = string.Empty;
    public string ParentParish { get; set; } = string.Empty;
    public int ParishStartYear { get; set; }
    public int ParishEndYear { get; set; }
    public string ParishCounty { get; set; } = string.Empty;
    public decimal ParishX { get; set; }
    public decimal ParishY { get; set; }
}
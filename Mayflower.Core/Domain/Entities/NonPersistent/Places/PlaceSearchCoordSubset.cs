namespace Mayflower.Core.Domain.Entities.NonPersistent.Places;

public class PlaceSearchCoordSubset
{
    public int Id { get; set; }

    public string Placesort { get; set; } = string.Empty;
    public string Ctyhistnm { get; set; } = string.Empty;

    public string Lat { get; set; } = string.Empty;
    public string Long { get; set; } = string.Empty;

}
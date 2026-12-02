namespace Mayflower.Core.Domain.Entities.NonPersistent.Places;

public class PlaceLocationDto
{
    public int Id { get; set; }
    public bool UpdateBirthCoordinates { get; set; }
    public bool UpdateAltCoordinates { get; set; }
    public string BirthLat { get; set; } = string.Empty;
    public string BirthLong { get; set; } = string.Empty;
    public string AltLat { get; set; } = string.Empty;
    public string AltLong { get; set; } = string.Empty;
}

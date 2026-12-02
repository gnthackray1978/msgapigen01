namespace FTMContext;

public class PersonLocation
{
    public int Id { get; set; }
    public bool NeedsPrimaryCoordinates { get; set; }
    public bool NeedsAlternateCoordinates { get; set; }

    public string Location { get; set; } = string.Empty;

    public string AltLocation { get; set; } = string.Empty;

    public string Lat { get; set; } = string.Empty;
    public string Lng { get; set; } = string.Empty;


    public string AltLat { get; set; } = string.Empty;
    public string AltLng { get; set; } = string.Empty;
}

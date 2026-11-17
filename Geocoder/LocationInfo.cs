namespace Geocoder;

public class LocationInfo
{
    public bool IsValid { get; set; } = false;

    public string Error { get; set; } = string.Empty;

    public bool IsUK()
    {
        return this.Country == "United Kingdom";
    }

    public string PostalTown { get; set; } = string.Empty;
    public string Political { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public string County { get; set; } = "";
    public string Country { get; set; } = string.Empty;

    public double lat { get; set; }
    public double lng { get; set; }
}
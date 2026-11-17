namespace Mayflower.Core.Domain.Entities.NonPersistent.Places
{
    public class PlaceLookup
    {
        public int PlaceId { get; set; }
        public string Place { get; set; } = string.Empty;

        public string Lat { get; set; } = string.Empty;
        public string Lng { get; set; } = string.Empty;

        public string PlaceFormatted { get; set; } = string.Empty;
        public string Results { get; set; } = string.Empty;
    }
}

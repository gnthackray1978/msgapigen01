namespace Mayflower.Core.Application.Models.Read
{
    public class PlaceModel
    {
        public int placeid { get; set; }
        public string place { get; set; } = string.Empty;
        public string placeformatted { get; set; } = string.Empty;
        public string results { get; set; } = string.Empty;
    }
}

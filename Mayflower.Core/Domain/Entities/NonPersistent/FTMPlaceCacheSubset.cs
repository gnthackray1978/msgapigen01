using Mayflower.Core.Domain.Entities.NonPersistent.Places;

namespace FTMContextNet.Domain.Entities.NonPersistent
{
    public class FTMPlaceCacheSubset
    {

        public int Id { get; set; }

        public int FTMPlaceId { get; set; }

        public string County { get; set; } = string.Empty;
        public string Country { get; set; } = string.Empty;
        public string FTMOrginalNameFormatted { get; set; } = string.Empty;
        public double location_lat { get; set; }
        public double location_long { get; set; }
        public DupeLocInfoTypes DupeLocInfoType { get; set; }
    }
}

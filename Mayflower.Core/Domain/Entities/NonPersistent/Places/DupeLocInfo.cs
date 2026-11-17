namespace Mayflower.Core.Domain.Entities.NonPersistent.Places
{
    public class DupeLocInfo
    {
        public int? Year { get; set; }
        public int PlaceID { get; set; }
        public DupeLocInfoTypes Type { get; set; }
    }
}

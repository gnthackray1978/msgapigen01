using MSGSharedData.Data.Services.interfaces.domain;

namespace MSGSharedData.Domain.Entities.Persistent.DNA
{
    public partial class PersonsOfInterest : ISingleYear, IName, Ilocation, IShardCMs, ITesterName
    {
        public long Id { get; set; }
        public long PersonId { get; set; }
        public string ChristianName { get; set; } = string.Empty;
        public string Surname { get; set; } = string.Empty;
        public int Year { get; set; }
        public string Location { get; set; } = string.Empty;
        public string BirthCounty { get; set; } = string.Empty;
        public string BirthCountry { get; set; } = string.Empty;
        public string TestDisplayName { get; set; } = string.Empty;
        public string TestAdminDisplayName { get; set; } = string.Empty;
        public string TreeUrl { get; set; } = string.Empty;
        public Guid TestGuid { get; set; }
        public double Confidence { get; set; }
        public double SharedCentimorgans { get; set; }
        public DateTime CreatedDate { get; set; }
        public bool RootsEntry { get; set; }
        public string Memory { get; set; } = string.Empty;
        public Guid KitId { get; set; }
        public string Name { get; set; } = string.Empty;
    }
}

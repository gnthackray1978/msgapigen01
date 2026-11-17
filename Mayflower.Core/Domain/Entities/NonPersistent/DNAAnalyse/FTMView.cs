namespace MSGSharedData.Domain.Entities.NonPersistent.DNAAnalyse
{
    public class FTMView
    {
        public int Id { get; set; }

        public string FirstName { get; set; } = string.Empty;
        public string Surname { get; set; } = string.Empty;

        public int YearStart { get; set; }
        public int YearEnd { get; set; }

        public string Location { get; set; } = string.Empty;
        public decimal BirthLat { get; set; }
        public decimal BirthLong { get; set; }

        public string AltLocationDesc { get; set; } = string.Empty;
        public string AltLocation { get; set; } = string.Empty;
        public decimal AltLat { get; set; }
        public decimal AltLong { get; set; }

        public string Origin { get; set; } = string.Empty;
        public int PersonId { get; set; }

        public bool DirectAncestor { get; set; }
    }
}

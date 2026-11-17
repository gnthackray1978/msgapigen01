namespace MSGSharedData.Domain.Entities.NonPersistent.DNAAnalyse
{
    public class Dupe
    {
        public int Id { get; set; }
        public int PersonId { get; set; }
        public string Ident { get; set; } = string.Empty;
        public string Origin { get; set; } = string.Empty;
        public int YearStart { get; set; }
        public int YearEnd { get; set; }
        public string Location { get; set; } = string.Empty;
        public string FirstName { get; set; } = string.Empty;
        public string Surname { get; set; } = string.Empty;
    }
}

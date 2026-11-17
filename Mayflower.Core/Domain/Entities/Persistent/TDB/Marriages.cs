using MSGSharedData.Data.Services.interfaces.domain;

namespace MSGSharedData.Domain.Entities.Persistent.TDB
{
    public partial class Marriages : Ilocation, ISingleYear, IMarriageParticipants
    {
        public int Id { get; set; }

        public string MaleCname { get; set; } = string.Empty;
        public string MaleSname { get; set; } = string.Empty;
        public string MaleLocation { get; set; } = string.Empty;
        public string MaleInfo { get; set; } = string.Empty;
        public string FemaleCname { get; set; } = string.Empty;
        public string FemaleSname { get; set; } = string.Empty;
        public string FemaleLocation { get; set; } = string.Empty;
        public string FemaleInfo { get; set; } = string.Empty;
        public string Date { get; set; } = string.Empty;
        public string Location { get; set; } = string.Empty;
        public int Year { get; set; }
        public string MarriageCounty { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
        public string Witness1 { get; set; } = string.Empty;
        public string Witness2 { get; set; } = string.Empty;
        public string Witness3 { get; set; } = string.Empty;
        public string Witness4 { get; set; } = string.Empty;
        public DateTime DateAdded { get; set; }
        public DateTime DateLastEdit { get; set; }
        public string OrigMaleSurname { get; set; } = string.Empty;
        public string OrigFemaleSurname { get; set; } = string.Empty;
        public string MaleOccupation { get; set; } = string.Empty;
        public string FemaleOccupation { get; set; } = string.Empty;
        public bool FemaleIsKnownWidow { get; set; }
        public bool MaleIsKnownWidower { get; set; }
        public bool IsBanns { get; set; }
        public bool IsLicence { get; set; }
        public int MaleBirthYear { get; set; }
        public int FemaleBirthYear { get; set; }
        public string UniqueRef { get; set; } = string.Empty;
        public int TotalEvents { get; set; }
        public int EventPriority { get; set; }
        public bool IsDeleted { get; set; }
    }
}

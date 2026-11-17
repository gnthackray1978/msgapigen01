using MSGSharedData.Data.Services.interfaces.domain;

namespace MSGSharedData.Domain.Entities.Persistent.TDB
{


    public partial class Persons : IPersonYears, IName,
        IFirstName, IBirthLocation, IDeathLocation, IFatherChristianName,
        IFatherOccupation, IFatherSurname, IMotherChristianName, IMotherSurname, ISource,
        IDeathCounty, IBirthCounty, IOccupation, ISpouseName, ISpouseSurname
    {
        public int Id { get; set; }
        //public int MotherId { get; set; }
        //public int FatherId { get; set; }
        public bool IsMale { get; set; }
        public string ChristianName { get; set; } = string.Empty;
        public string Surname { get; set; } = string.Empty;
        public string Location { get; set; } = string.Empty;
        public string BirthDateStr { get; set; } = string.Empty;
        public string BaptismDateStr { get; set; } = string.Empty;
        public string DeathDateStr { get; set; } = string.Empty;
        public string DeathLocation { get; set; } = string.Empty;
        public string FatherChristianName { get; set; } = string.Empty;
        public string FatherSurname { get; set; } = string.Empty;
        public string MotherChristianName { get; set; } = string.Empty;
        public string MotherSurname { get; set; } = string.Empty;
        public string Notes { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
        public int BirthInt { get; set; }
        public int BapInt { get; set; }
        public int DeathInt { get; set; }
        public string DeathCounty { get; set; } = string.Empty;
        public string BirthCounty { get; set; } = string.Empty;
        public DateTime DateAdded { get; set; }
        public DateTime DateLastEdit { get; set; }
        public string OrigSurname { get; set; } = string.Empty;
        public string OrigFatherSurname { get; set; } = string.Empty;
        public string OrigMotherSurname { get; set; } = string.Empty;
        public string Occupation { get; set; } = string.Empty;
        public string ReferenceLocation { get; set; } = string.Empty;
        public string ReferenceDateStr { get; set; } = string.Empty;
        public int ReferenceDateInt { get; set; }
        public string SpouseName { get; set; } = string.Empty;
        public string SpouseSurname { get; set; } = string.Empty;
        public string FatherOccupation { get; set; } = string.Empty;
        public string UniqueRef { get; set; } = string.Empty;
        public int TotalEvents { get; set; }
        public int EventPriority { get; set; }
        public int EstBirthYearInt { get; set; }
        public int EstDeathYearInt { get; set; }
        public bool IsEstBirth { get; set; }
        public bool IsEstDeath { get; set; }
        public bool IsDeleted { get; set; }
    }
}

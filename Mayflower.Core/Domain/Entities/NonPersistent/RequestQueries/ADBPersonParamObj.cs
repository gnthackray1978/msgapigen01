using MSGSharedData.Data.Services.interfaces.domain;

namespace MSGSharedData.Domain.Entities.NonPersistent.RequestQueries
{
    public class ADBPersonParamObj : ISurname, IYearRange, ISortable
    {

        //     public MetaData Meta { get; set; } = new MetaData();

        public string Location { get; set; } = string.Empty;
        public string FirstName { get; set; } = string.Empty;
        public string Surname { get; set; } = string.Empty;
        public string BirthLocation { get; set; } = string.Empty;
        public string DeathLocation { get; set; } = string.Empty;
        public string FatherChristianName { get; set; } = string.Empty;
        public string FatherSurname { get; set; } = string.Empty;
        public string MotherChristianName { get; set; } = string.Empty;
        public string MotherSurname { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
        public string DeathCounty { get; set; } = string.Empty;
        public string BirthCounty { get; set; } = string.Empty;
        public string Occupation { get; set; } = string.Empty;
        public string SpouseName { get; set; } = string.Empty;
        public string SpouseSurname { get; set; } = string.Empty;
        public string FatherOccupation { get; set; } = string.Empty;



        public int Limit { get; set; }
        public int Offset { get; set; }
        public string SortColumn { get; set; } = string.Empty;
        public string SortOrder { get; set; } = string.Empty;
        public int YearStart { get; set; }
        public int YearEnd { get; set; }
    }
}
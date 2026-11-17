using MSGSharedData.Data.Services.interfaces.domain;

namespace MSGSharedData.Domain.Entities.NonPersistent.RequestQueries
{
    public class DNASearchParamObj : ISurname, IYearRange, ISortable, Ilocation, ITesterName
    {
        public string Location { get; set; } = string.Empty;
        public string Surname { get; set; } = string.Empty;
        public int Limit { get; set; }
        public int Offset { get; set; }
        public string SortColumn { get; set; } = string.Empty;
        public string SortOrder { get; set; } = string.Empty;
        public int YearStart { get; set; }
        public int YearEnd { get; set; }
        public int MinCM { get; set; }
        public string TreeName { get; set; } = string.Empty;
      //  public string Country { get; set; }
        public string Origin { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;
        public bool IsPaternal { get; set; }
        public bool IsMaternal { get; set; }
    }
}
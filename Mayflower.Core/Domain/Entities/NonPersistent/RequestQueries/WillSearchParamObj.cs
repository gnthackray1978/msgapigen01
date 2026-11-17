using MSGSharedData.Data.Services.interfaces.domain;

namespace MSGSharedData.Domain.Entities.NonPersistent.RequestQueries
{


    public class WillSearchParamObj //: IYearRange, ISortable
    {
        //    public MetaData Meta { get; set; } = new MetaData();

      //  public string Error { get; set; }

        //public string LoginInfo { get; set; }


        public string RefArg { get; set; } = string.Empty;

        public string Desc { get; set; } = string.Empty;

        public string Place { get; set; } = string.Empty;

        public string Surname { get; set; } = string.Empty;
        public int Limit { get; set; }
        public int Offset { get; set; }

        public string SortColumn { get; set; } = string.Empty;
        public string SortOrder { get; set; } = string.Empty;

        public int YearStart { get; set; }
        public int YearEnd { get; set; }

    }
}

namespace MSGSharedData.Domain.Entities.NonPersistent.RequestQueries
{
    public class ADBParishParamObj
    {

        //   public MetaData Meta { get; set; } = new MetaData();


        public string ParishName { get; set; } = string.Empty;

        public string County { get; set; } = string.Empty;
        public string SortColumn { get; set; } = string.Empty;
        public string SortOrder { get; set; } = string.Empty;

        public int Limit { get; set; }
        public int Offset { get; set; }


    }
}
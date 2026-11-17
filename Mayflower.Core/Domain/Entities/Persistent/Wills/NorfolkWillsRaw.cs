namespace MSGSharedData.Domain.Entities.Persistent.Wills
{
    public partial class NorfolkWillsRaw
    {
        public int Id { get; set; }
        public string Link { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string DateRange { get; set; } = string.Empty;
        public string CatalogueRef { get; set; } = string.Empty;
    }
}

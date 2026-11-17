namespace MSGSharedData.Domain.Entities.Persistent.TDB
{
    public partial class SourceTypes
    {
        public int Id { get; set; }
        public string SourceTypeDesc { get; set; } = string.Empty;
        public string SourceDateAdded { get; set; } = string.Empty;
    }
}

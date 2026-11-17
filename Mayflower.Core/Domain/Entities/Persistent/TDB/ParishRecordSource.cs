namespace MSGSharedData.Domain.Entities.Persistent.TDB
{
    public partial class ParishRecordSource
    {
        public int Id { get; set; }
        public string RecordTypeName { get; set; } = string.Empty;
        public string RecordTypeDescription { get; set; } = string.Empty;
    }
}

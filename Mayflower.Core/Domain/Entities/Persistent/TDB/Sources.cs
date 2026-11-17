using MSGSharedData.Data.Services.interfaces.domain;

namespace MSGSharedData.Domain.Entities.Persistent.TDB
{
    public partial class Sources : IYearRange, Ilocation, ISourceRef
    {
        public int Id { get; set; }
        public string SourceRef { get; set; } = string.Empty;
        public int YearStart { get; set; }
        public int YearEnd { get; set; }
        public string SourceDateStr { get; set; } = string.Empty;
        public string SourceDateStrTo { get; set; } = string.Empty;
        public string SourceDescription { get; set; } = string.Empty;
        public string Location { get; set; } = string.Empty;
        public bool IsCopyHeld { get; set; }
        public bool IsViewed { get; set; }
        public bool IsThackrayFound { get; set; }
        public DateTime DateAdded { get; set; }
        public int UserId { get; set; }
        public string SourceNotes { get; set; } = string.Empty;
        public int SourceFileCount { get; set; }
    }
}

namespace MSGSharedData.Domain.Entities.NonPersistent.DNAAnalyse
{
    public class TreeRec
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Origin { get; set; } = string.Empty;
        public int PersonCount { get; set; }

        public string GroupNumber { get; set; } = string.Empty;

        public int CM { get; set; }
        public bool Located { get; set; }
    }
}

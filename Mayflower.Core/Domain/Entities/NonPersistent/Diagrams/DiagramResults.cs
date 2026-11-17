namespace MSGSharedData.Domain.Entities.NonPersistent.Diagrams
{
    public class DiagramResults<T>
    {
        public IEnumerable<T> rows { get; set; } = Array.Empty<T>();

        public int TotalRows { get; set; }

        public int GenerationsCount { get; set; }

        public int MaxGenerationLength { get; set; }

        public string Error { get; set; } = string.Empty;

        public string LoginInfo { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;

    }
}

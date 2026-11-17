namespace MSGSharedData.Domain.Entities.NonPersistent.Images
{
    public class ApiParentImages
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Info { get; set; } = string.Empty;
        public int From { get; set; }
        public int To { get; set; }
        public string Page { get; set; } = string.Empty;

    }
}

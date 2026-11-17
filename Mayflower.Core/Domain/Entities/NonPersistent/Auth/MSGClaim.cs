namespace MSGSharedData.Domain.Entities.NonPersistent.Auth
{
    public class MSGClaim
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string Type { get; set; } = string.Empty;

        public string Subject { get; set; } = string.Empty;

        public string Value { get; set; } = string.Empty;

    }
}
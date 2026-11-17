namespace MSGSharedData.Domain.Entities.NonPersistent.SiteMetaData
{
    public class Site
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;

        public string DefaultPageName { get; set; } = string.Empty;

        public string DefaultPageTitle { get; set; } = string.Empty;

        public string Error { get; set; } = string.Empty;

    }


}
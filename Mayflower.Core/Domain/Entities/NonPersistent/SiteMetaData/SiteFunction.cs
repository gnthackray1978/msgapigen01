namespace MSGSharedData.Domain.Entities.NonPersistent.SiteMetaData
{
    public class SiteFunction
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string PageName { get; set; } = string.Empty;

        public int ApplicationId { get; set; }

        public string PageTitle { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        public string Error { get; set; } = string.Empty;

    }



}


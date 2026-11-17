namespace MSGSharedData.Domain.Entities.NonPersistent.Images
{


    public class ApiImage
    {
        public int Id { get; set; }
        public string Path { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Info { get; set; } = string.Empty;

        public int ParentImageId { get; set; }

    }



}


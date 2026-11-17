namespace MSGSharedData.Domain.Entities.Persistent.MSGCore.Auth
{
    public partial class Msgblogs
    {
        public Msgblogs()
        {

        }

        public int Id { get; set; }
        public string Text { get; set; } = string.Empty;
        public int Level { get; set; }
        public string Title { get; set; } = string.Empty;

        public string LinkURL { get; set; } = string.Empty;

        public string LinkDescription { get; set; } = string.Empty;

        public string ImageURL { get; set; } = string.Empty;

        public string ImageDescription { get; set; } = string.Empty;

        public DateTime DateLastEdit { get; set; }
    }
}

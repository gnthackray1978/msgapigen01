namespace MSGSharedData.Domain.Entities.Persistent.MSGCore.Auth
{
    public partial class MsgPages
    {
        public MsgPages()
        {

        }

        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;

    }
}

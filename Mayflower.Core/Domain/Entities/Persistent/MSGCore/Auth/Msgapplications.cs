namespace MSGSharedData.Domain.Entities.Persistent.MSGCore.Auth
{

    public partial class Msgapplications
    {
        public Msgapplications()
        {
            MsgapplicationMapGroup = new HashSet<MsgapplicationMapGroup>();
        }

        public int Id { get; set; }
        public string ApplicationName { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;
        public int DefaultPage { get; set; }

        public bool Restricted { get; set; }

        public virtual ICollection<MsgapplicationMapGroup> MsgapplicationMapGroup { get; set; }
    }
}

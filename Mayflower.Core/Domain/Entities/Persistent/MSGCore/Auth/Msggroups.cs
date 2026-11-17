namespace MSGSharedData.Domain.Entities.Persistent.MSGCore.Auth
{
    public partial class Msggroups
    {
        public Msggroups()
        {
            MsgapplicationMapGroup = new HashSet<MsgapplicationMapGroup>();
            MsgfunctionMapGroup = new HashSet<MsgfunctionMapGroup>();
            MsggroupMapUser = new HashSet<MsggroupMapUser>();
        }

        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;

        public virtual ICollection<MsgapplicationMapGroup> MsgapplicationMapGroup { get; set; }
        public virtual ICollection<MsgfunctionMapGroup> MsgfunctionMapGroup { get; set; }
        public virtual ICollection<MsggroupMapUser> MsggroupMapUser { get; set; }
    }
}

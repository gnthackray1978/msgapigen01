using System.Security.Claims;

namespace MSGSharedData.Domain.Entities.NonPersistent.RequestQueries
{
    public class MetaData
    {
        public ClaimsPrincipal User { get; set; } = new();

        public Exception? ClaimsException { get; set; }

        public string LoginInfo { get; set; } = string.Empty;


        public string Error { get; set; } = string.Empty;
    }
}
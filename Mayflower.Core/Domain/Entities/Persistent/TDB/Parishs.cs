using MSGSharedData.Data.Services.interfaces.domain;

namespace MSGSharedData.Domain.Entities.Persistent.TDB
{


    public partial class Parishs : ICounty, IParishName
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string ParishRegistersDeposited { get; set; } = string.Empty;
        public string ParishNotes { get; set; } = string.Empty;
        public string ParentParish { get; set; } = string.Empty;
        public int ParishStartYear { get; set; }
        public int ParishEndYear { get; set; }
        public string County { get; set; } = string.Empty;
        public decimal ParishX { get; set; }
        public decimal ParishY { get; set; }
    }
}

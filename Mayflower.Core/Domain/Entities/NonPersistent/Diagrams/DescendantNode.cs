namespace MSGSharedData.Domain.Entities.NonPersistent.Diagrams
{
    //todo work out subqueries


    public class DescendantNode
    {

        public int Id { get; set; }
        public int ChildCount { get; set; }
        public List<int> ChildIdxLst { get; set; } = new();

        public int ChildIdx { get; set; }

        public List<int> ChildLst { get; set; } = new();
        //   public List<object> Children { get; set; }
        public int DescendantCount { get; set; }
        //  public object Father { get; set; }
        public int FatherId { get; set; }
        public int FatherIdx { get; set; }
        public int GenerationIdx { get; set; }
        public int Index { get; set; }
        public bool IsDisplayed { get; set; }
        public bool IsFamilyEnd { get; set; }
        public bool IsFamilyStart { get; set; }
        public bool IsHtmlLink { get; set; }
        public bool IsParentalLink { get; set; }
        public int MotherId { get; set; }
        public int MotherIdx { get; set; }
        public int PersonId { get; set; }
        public List<int> SpouseIdxLst { get; set; } = new();
        public List<int> SpouseIdLst { get; set; } = new();
        public string ChristianName { get; set; } = string.Empty;
        public string Surname { get; set; } = string.Empty;
        public string BirthLocation { get; set; } = string.Empty;
        public string DOB { get; set; } = string.Empty;

        public int RelationType { get; set; }
    }
}

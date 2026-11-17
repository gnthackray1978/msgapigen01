namespace FTMContextNet.Domain.Entities.NonPersistent.Matches;

public class Item
{
    public int PersonId { get; set; }
    public string Origin { get; set; } = string.Empty;
    public int YearFrom { get; set; }

}
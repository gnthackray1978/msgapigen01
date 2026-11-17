namespace MSGSharedData.Domain.Entities.NonPersistent.DNAAnalyse;

public class FTMPersonSummary
{
    public int Id { get; set; }

    public string TreeName { get; set; } = string.Empty;

    public string FirstName { get; set; } = string.Empty;
    public string Surname { get; set; } = string.Empty;

    public int YearStart { get; set; }
    public int YearEnd { get; set; }

}
namespace MSGSharedData.Domain.Entities.NonPersistent.Wills
{
    public class Will
    {
        public int Id { get; set; }

        public string DateString { get; set; } = string.Empty;

        public string Url { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        public string Collection { get; set; } = string.Empty;

        public string Reference { get; set; } = string.Empty;

        public string Place { get; set; } = string.Empty;

        public int Year { get; set; }

        public int Typ { get; set; }

        public string FirstName { get; set; } = string.Empty;

        public string Surname { get; set; } = string.Empty;

        public string Occupation { get; set; } = string.Empty;

        public string Aliases { get; set; } = string.Empty;

        public string Error { get; set; } = string.Empty;

    }



}


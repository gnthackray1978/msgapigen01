using System;
using System.Collections.Generic;
using System.Linq;

namespace FTMContextNet.Domain.Entities.NonPersistent.Person
{
    public class PersonPlace : IComparable<PersonPlace>
    {
        public string PlaceFormatted { get; set; } = string.Empty;

        public string Place { get; set; } = string.Empty;

        public int GoogleCacheId { get; set; }

        public int PlaceLibId { get; set; }

        public string Country { get; set; } = string.Empty;

        public string County { get; set; } = string.Empty;

        public string Lat { get; set; } = string.Empty;

        public string Lon { get; set; } = string.Empty;

        public int CompareTo(PersonPlace? obj)
        {
            return obj is null ? 1 : PlaceFormatted.CompareTo(obj.PlaceFormatted);
        }

        public IEnumerable<string> GetComponents()
        {
            var placeParts = PlaceFormatted.Split("/").SkipLast(2);

            return placeParts;
        }

    }
}

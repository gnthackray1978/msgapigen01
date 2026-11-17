
using System;
using System.Collections.Generic;
using GeoCoordinatePortable;
using GoogleMapsHelpers;

namespace FTMContextNet.Domain.Entities.NonPersistent.Person
{
    public class PersonIdentifier : IEquatable<PersonIdentifier>
    {
        public int Id { get; set; }
        public string NameKey { get; set; } = string.Empty;
        public string SurnameKey { get; set; } = string.Empty;
     //   public List<string> AssociatedLocations { get; set; }

        public string County { get; set; } = string.Empty;

        public decimal Lng { get; set; }

        public decimal Lat { get; set; }

        public int BirthYearFrom { get; set; }
        public int BirthYearTo { get; set; }
        public string Origin { get; set; } = string.Empty;
        public string Surname { get; set; } = string.Empty;


        public bool Equals(PersonIdentifier? other)
        {
            if (other is null) return false;
            bool? validBirthDates = null;
            bool? validLocations = null;

            if (other == null) 
                return false;

            bool isMat = this.Origin.ToLower().Contains("|mat");
            bool isPat = this.Origin.ToLower().Contains("|pat");

            bool isOtherSideMat = other.Origin.ToLower().Contains("|mat");
            bool isOtherSidePat = other.Origin.ToLower().Contains("|pat");

            if (isMat && isOtherSidePat)
                return false;

            if (isPat && isOtherSideMat)
                return false;

            if (this.Origin == other.Origin)
                return false;

            if (this.NameKey != other.NameKey)
                return false;

            if (this.SurnameKey != other.SurnameKey)
                return false;

            //if we have valid birth dates for comparison
            if (this.BirthYearFrom > 0 && this.BirthYearTo > 0 
                                       && other.BirthYearFrom > 0 && other.BirthYearTo > 0)
            {
                validBirthDates = MatchBirthYear(other);

                if (!validBirthDates.Value)
                    return false;
            }

            // we need either a valid county or valid coords for both
            if ((other.IsValidCoords() && this.IsValidCoords()) ||
                (other.IsValidCounty() && this.IsValidCounty()))
            {
                validLocations = MatchLocations(other);

                if (!validLocations.Value)
                    return false;
            }

          
            //if the name and the origin match then we'll say they're equal at this point.

            return true;
        }

        public static PersonIdentifier Create(int id, int birthFrom, int birthTo, string origin, 
            string county, decimal lng, decimal lat, string surname, string firstName)
        {
            var returnObj = new PersonIdentifier
            {
                BirthYearFrom = birthFrom,
                BirthYearTo = birthTo,
                Origin = origin,
                Surname =  surname,
                Id = id,
                SurnameKey = Misc.Misc.MakeKey(firstName),
                NameKey = Misc.Misc.MakeKey(surname),
                County = county,
                Lng = lng,
                Lat = lat

            };


            //var trimmedLocations = linkedLocations.Trim();

            //if (trimmedLocations.Contains(","))
            //    returnObj.AssociatedLocations.AddRange(trimmedLocations.Split(','));
            //else
            //    returnObj.AssociatedLocations.Add(trimmedLocations);

            return returnObj;
        }

        public bool MatchBirthYear(PersonIdentifier p2) {

            if (p2.BirthYearFrom == p2.BirthYearTo && BirthYearTo == BirthYearFrom)
            {
                return  Math.Abs(p2.BirthYearFrom - BirthYearFrom) <= 3;
            }

            if (p2.BirthYearFrom > this.BirthYearTo) return false;

            if (p2.BirthYearTo < this.BirthYearFrom) return false;

            return true;
        }

        public bool MatchLocations(PersonIdentifier p2)
        {
            if (p2.IsValidCoords() && this.IsValidCoords())
            {
                var d = Point.CalcDistance(decimal.ToDouble(p2.Lat) , decimal.ToDouble(p2.Lng), decimal.ToDouble(this.Lat), decimal.ToDouble(this.Lng));

                return d <=5 ;
            }

            if (p2.IsValidCounty() && this.IsValidCounty())
            {
                return this.County == p2.County;
            }
           
            return true;
        }

        public bool IsValidCoords()
        {
            return (this.Lat != 0 && this.Lng != 0);
        }

        public bool IsValidCounty()
        {
            return !string.IsNullOrEmpty(this.County);
        }

    }
}

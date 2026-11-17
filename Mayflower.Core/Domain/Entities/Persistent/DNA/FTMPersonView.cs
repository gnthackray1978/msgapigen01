using FTMContextNet.Domain.ExtensionMethods;
using QuickGed.Types;
using System;
using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using MSGSharedData.Data.Services.interfaces.domain;

namespace FTMContextNet.Domain.Entities.Persistent.Cache
{
    public partial class FTMPersonView: IEquatable<FTMPersonView>, IYearRange, IName, IPreciseLocation, IOrigin
    {
        public static FTMPersonView CreateUnknownPerson(int id, int personId, string origin)
        {
            return new FTMPersonView()
            {
                FirstName = "",
                Surname = "unk",
                Origin = origin,
                Id = id,
                PersonId = personId

            };
        }
        public static FTMPersonView Create(Person person) {
            var fTmPersonView = new FTMPersonView
            {
               // Id = idCounter,
                PersonId = person.Id,
                YearStart = person.BirthYearFrom,
                YearEnd = person.BirthYearTo,
                AltLat = 0,
                AltLocation = !string.IsNullOrEmpty(person.DeathLocation) ? person.DeathLocation : person.Residence,
                AltLocationDesc = !string.IsNullOrEmpty(person.DeathLocation) ? "Burial" : person.ResidenceDescription,
                AltLong =0,
                Location = person.BirthLocation,
                Lat = 0,
                Lng = 0,
                FirstName = person.Forename,
                Surname = person.FamilyName,
                Origin = person.Origin?? "",
                DirectAncestor = person.IsDirectAncestor,
                LinkedLocations = person.AllLocations(),
                FatherId = person.FatherId,
                MotherId = person.MotherId,
                LinkNode = person.IsLinkNode,
                RootPerson = person.IsRootPerson
            };

            return fTmPersonView;
        }

        public int Id { get; set; }

        public string FirstName { get; set; } = string.Empty;
        public string Surname { get; set; } = string.Empty;

        public int YearStart { get; set; }
        public int YearEnd { get; set; }

        public string Location { get; set; } = string.Empty;
        public decimal Lat { get; set; }
        public decimal Lng { get; set; }

        public string AltLocationDesc { get; set; } = string.Empty;
        public string AltLocation { get; set; } = string.Empty;
        public decimal AltLat { get; set; }
        public decimal AltLong { get; set; }

        public string Origin { get; set; } = string.Empty;

        [MaxLength(100)]
        public string? SubTreeName { get; set; }

        [MaxLength(100)]
        public string? Lineage { get; set; }

        [MaxLength(100)]
        public string? SegInfo { get; set; }

        [MaxLength(100)]
        public string? Source { get; set; }

        [MaxLength(100)]
        public string? SubGroup { get; set; }

        [Precision(12, 4)]
        public decimal? CmAmount { get; set; }

        public bool DirectAncestor { get; set; }

        public int PersonId { get; set; }

        public int FatherId { get; set; }

        public int MotherId { get; set; }

        public string LinkedLocations { get; set; } = string.Empty;

        public int ImportId { get; set; }

        public bool LocationsCached { get; set; }

        public bool RootPerson { get; set; }

        public bool LinkNode { get; set; }

        public int UserId { get; set; }

        //Function to implement getHashCode
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 23 + Id.GetHashCode();
                hash = hash * 23 + FirstName.GetHashCode();
                hash = hash * 23 + Surname.GetHashCode();
                hash = hash * 23 + YearStart.GetHashCode();
                hash = hash * 23 + YearEnd.GetHashCode();
                hash = hash * 23 + Location.GetHashCode();
                hash = hash * 23 + Lat.GetHashCode();
                hash = hash * 23 + Lng.GetHashCode();
                hash = hash * 23 + AltLocationDesc.GetHashCode();
                hash = hash * 23 + AltLocation.GetHashCode();
                hash = hash * 23 + AltLat.GetHashCode();
                hash = hash * 23 + AltLong.GetHashCode();
                hash = hash * 23 + Origin.GetHashCode();
                hash = hash * 23 + DirectAncestor.GetHashCode();
                hash = hash * 23 + PersonId.GetHashCode();
                hash = hash * 23 + FatherId.GetHashCode();
                hash = hash * 23 + MotherId.GetHashCode();
                hash = hash * 23 + LinkedLocations.GetHashCode();
                hash = hash * 23 + ImportId.GetHashCode();
                hash = hash * 23 + LocationsCached.GetHashCode();
                hash = hash * 23 + RootPerson.GetHashCode();
                hash = hash * 23 + LinkNode.GetHashCode();
                hash = hash * 23 + UserId.GetHashCode();
                hash = hash * 23 + (SubTreeName?.GetHashCode() ?? 0);
                hash = hash * 23 + (Lineage?.GetHashCode() ?? 0);
                hash = hash * 23 + (SegInfo?.GetHashCode() ?? 0);
                hash = hash * 23 + (Source?.GetHashCode() ?? 0);
                hash = hash * 23 + (SubGroup?.GetHashCode() ?? 0);
                hash = hash * 23 + (CmAmount?.GetHashCode() ?? 0);
                return hash;
            }
        }
    
        //Function to implement Equals
        public bool Equals(FTMPersonView? other)
        {
            if (other is null) return false;
            if (this.Id != other.Id) return false;
            if (this.FirstName != other.FirstName) return false;
            if (this.Surname != other.Surname) return false;
            if (this.YearStart != other.YearStart) return false;
            if (this.YearEnd != other.YearEnd) return false;
            if (this.Location != other.Location) return false;
            if (this.Lat != other.Lat) return false;
            if (this.Lng != other.Lng) return false;
            if (this.AltLocationDesc != other.AltLocationDesc) return false;
            if (this.AltLocation != other.AltLocation) return false;
            if (this.AltLat != other.AltLat) return false;
            if (this.AltLong != other.AltLong) return false;
            if (this.Origin != other.Origin) return false;
            if (this.DirectAncestor != other.DirectAncestor) return false;
            if (this.PersonId != other.PersonId) return false;
            if (this.FatherId != other.FatherId) return false;
            if (this.MotherId != other.MotherId) return false;
            if (this.LinkedLocations != other.LinkedLocations) return false;
            if (this.ImportId != other.ImportId) return false;
            if (this.LocationsCached != other.LocationsCached) return false;
            if (this.RootPerson != other.RootPerson) return false;
            if (this.LinkNode != other.LinkNode) return false;
            if (this.UserId != other.UserId) return false;
            if (this.SubTreeName != other.SubTreeName) return false;
            if (this.Lineage != other.Lineage) return false;
            if (this.SegInfo != other.SegInfo) return false;
            if (this.Source != other.Source) return false;
            if (this.SubGroup != other.SubGroup) return false;
            if (this.CmAmount != other.CmAmount) return false;

            return true;
        }

        //Function to implement Equals
        public override bool Equals(object? obj)
        {
            if (obj is null) return false;
            return this.Equals(obj as FTMPersonView);
        }
    }
}

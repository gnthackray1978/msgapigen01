namespace FTMContextNet.Domain.Entities.Persistent.Cache;
using System;

public partial class IgnoreList: IEquatable<IgnoreList>
{
    public int Id { get; set; }
    public string Person1 { get; set; } = string.Empty;

    public string Person2 { get; set; } = string.Empty;

    //Function to implement getHashCode
    public override int GetHashCode()
    {
        unchecked
        {
            int hash = 17;
            hash = hash * 23 + Id.GetHashCode();
            hash = hash * 23 + Person1.GetHashCode();
            hash = hash * 23 + Person2.GetHashCode();
            return hash;
        }
    }

    //Function to implement Equals
    public bool Equals(IgnoreList? other)
    {
            if (other is null) return false;
        if (this.Id != other.Id) return false;
        if (this.Person1 != other.Person1) return false;
        if (this.Person2 != other.Person2) return false;

        return true;
    }

    //Function to implement Equals
    public override bool Equals(object? obj)
    {
            if (obj is null) return false;
        return this.Equals(obj as IgnoreList);
    }
}
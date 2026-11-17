using System.Collections.Generic;
using Mayflower.Core.Domain.Entities.NonPersistent.Places;

namespace Mayflower.Core.Domain.Caching;

public interface IPlaceLookupCache
{
    
    List<PlaceLookup> PlaceLookups { get; set; }
    bool Exists(string place);
    PlaceLookup? Search(string place);

    public void Load();
}
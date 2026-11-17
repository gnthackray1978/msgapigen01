using Mayflower.Core.Domain.Formatting;
using System.Collections.Generic;
using Mayflower.Core.Data.Repositories.Places;
using Mayflower.Core.Domain.Entities.NonPersistent.Places;

namespace Mayflower.Core.Domain.Caching;

public class PlaceLookupCache : IPlaceLookupCache
{
    private readonly IPlaceNameFormatter _placeNameFormatter;
    private readonly IPlaceRepository _placeRepository;

    public List<PlaceLookup> PlaceLookups { get; set; } = new();
 
    public PlaceLookupCache(IPlaceRepository placeRepository, IPlaceNameFormatter placeNameFormatter)
    {
        _placeRepository = placeRepository;
        _placeNameFormatter = placeNameFormatter;
    }

    public void Load()
    {
        PlaceLookups = _placeRepository.GetCachedPlaces();  
        PlaceLookups.Sort((s, y) => s.PlaceFormatted.CompareTo(y.PlaceFormatted));
    }

    public bool Exists(string place)
    {
        place = _placeNameFormatter.Format(place);

        var loc = PlaceLookups.BinarySearch(new PlaceLookup { PlaceFormatted = place }
            , Comparer<PlaceLookup>
                .Create((s, y) => s.PlaceFormatted.ToLower().CompareTo(y.PlaceFormatted.ToLower())));

        return loc >= 0;
    }

    public PlaceLookup? Search(string place)
    {
        place = _placeNameFormatter.Format(place);

        var loc = PlaceLookups.BinarySearch(new PlaceLookup { PlaceFormatted = place }
            , Comparer<PlaceLookup>
                .Create((s, y) => s.PlaceFormatted.CompareTo(y.PlaceFormatted)));
        
        int idx = 0 - loc -1;

        if (loc < 0 && idx < PlaceLookups.Count)
        {
            PlaceLookup s = PlaceLookups[idx];

            return s;
        }

        return loc < 0 ? null : PlaceLookups[loc];
    }
}
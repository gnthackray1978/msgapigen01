using Mayflower.Core.Domain.Entities.NonPersistent.Places;

namespace Mayflower.Core.Domain.Caching
{
    public interface IPlaceLibCoordCache
    {
        string? validateCounty(string county);

        /// <summary>
        /// Searchs for PlaceSubset with Lat and Long in it for given places and county
        /// </summary>
        /// <param name="places">ANY CASE</param>
        /// <param name="county">ANY CASE</param>
        /// <returns></returns>
        PlaceSearchCoordSubset? Search(IEnumerable<string> places, string county);

        /// <summary>
        /// Search place library database
        /// </summary>
        /// <param name="placeName">LOWERCASE</param>
        /// <param name="county">CAMELCASE</param>
        /// <returns></returns>
        PlaceSearchCoordSubset? PlaceSearchCoordSubset(string placeName, string? county);
    }

}

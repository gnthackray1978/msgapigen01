using FTMContextNet.Application.Models.Read;
using FTMContextNet.Domain.Entities.NonPersistent;
using FTMContextNet.Domain.Entities.Persistent.Cache;
using Mayflower.Core.Application.Models.Read;
using Mayflower.Core.Domain.Entities.NonPersistent.Places;

namespace FTMContextNet.Application.Mapping;

public interface IReadModelMapper
{
    InfoModel Map(Info source);
    List<PlaceModel> Map(IEnumerable<PlaceLookup> source);
    List<ImportModel> Map(IEnumerable<TreeImport> source);
}

public sealed class ReadModelMapper : IReadModelMapper
{
    public InfoModel Map(Info source) => new()
    {
        Unsearched = source.Unsearched,
        NotFound = source.NotFound,
        BadLocationsCount = source.BadLocationsCount,
        PlacesCount = source.PlacesCount,
        DupeEntryCount = source.DupeEntryCount,
        TreeRecordCount = source.TreeRecordCount,
        PersonViewCount = source.PersonViewCount,
        OriginMappingCount = source.OriginMappingCount,
        MarriagesCount = source.MarriagesCount,
        Results = source.Results.ToList()
    };

    public List<PlaceModel> Map(IEnumerable<PlaceLookup> source) => source.Select(item => new PlaceModel
    {
        place = item.Place,
        placeformatted = item.PlaceFormatted,
        placeid = item.PlaceId,
        results = item.Results
    }).ToList();

    public List<ImportModel> Map(IEnumerable<TreeImport> source) => source.Select(item =>
    {
        DateTime.TryParse(item.DateImported, out var imported);
        return new ImportModel
        {
            Id = item.Id,
            FileName = item.FileName,
            FileSize = item.FileSize,
            DateImported = imported,
            Selected = item.Selected,
            UserId = item.UserId,
            DupesProcessed = item.DupesProcessed,
            MissingLocationsProcessed = item.MissingLocationsProcessed,
            PersonsProcessed = item.PersonsProcessed,
            CCProcessed = item.CCProcessed,
            GeocodingProcessed = item.GeocodingProcessed
        };
    }).ToList();
}

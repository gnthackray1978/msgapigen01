using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using FTMContextNet.Data.Repositories.GedImports;
using MSGIdent;
using FTMContextNet.Domain.Commands;
using LoggingLib;
using MediatR;
using Mayflower.Core.Data.Repositories.Places;
using Mayflower.Core.Domain.Formatting;
using Mayflower.Core.Domain.Caching;
using MSG.CommonTypes;
using FTMContextNet.Data.Repositories.TreeAnalysis;
using Mayflower.Core.Domain.Entities.NonPersistent.Places;

namespace FTMContextNet.Application.UserServices.UpdatePersonLocations;

public class UpdatePersonLocations : IRequestHandler<UpdatePersonLocationsCommand, CommandResult>
{
    private readonly IPlaceRepository _placeRepository;

    private readonly IPersistedCacheRepository _persistedCacheRepository;

    private readonly IPersistedImportCacheRepository _persistedImportCacheRepository;

    private readonly IAuth _auth;

    private readonly Ilog _ilog;

    public UpdatePersonLocations(IPlaceRepository placeRepository, 
        IPersistedCacheRepository persistedCacheRepository,
        IPersistedImportCacheRepository persistedImportCacheRepository,
        Ilog logger, IAuth auth)
    {
        _persistedCacheRepository = persistedCacheRepository;

        _persistedImportCacheRepository = persistedImportCacheRepository;

        _placeRepository = placeRepository;

        _auth = auth;

        _ilog = logger;
    }
    /// <summary>
    /// Update lat and long fields in the persons table.
    /// </summary>
    private void Execute(int importId, int userId)
    {
        var locations = _persistedCacheRepository.GetPersonMapLocations(importId, userId);
        _ilog.WriteLine("UpdatePersonLocations: " + locations.Count + " locations", 2);
        if (locations.Count == 0)
        {
            _persistedImportCacheRepository.SetCCProcessed(importId, userId);
            return;
        }

        var placeCache = new PlaceLookupCache(_placeRepository, new PlaceNameFormatter());

        placeCache.Load();

        var updates = new List<PlaceLocationDto>();

        foreach (var location in locations)
        {
            var update = new PlaceLocationDto { Id = location.Id };
            if (location.NeedsPrimaryCoordinates && TryCoordinates(placeCache.Search(location.Location), out var lat, out var lng))
            {
                update.UpdateBirthCoordinates = true;
                update.BirthLat = lat.ToString(CultureInfo.InvariantCulture);
                update.BirthLong = lng.ToString(CultureInfo.InvariantCulture);
            }

            if (location.NeedsAlternateCoordinates && TryCoordinates(placeCache.Search(location.AltLocation), out var altLat, out var altLng))
            {
                update.UpdateAltCoordinates = true;
                update.AltLat = altLat.ToString(CultureInfo.InvariantCulture);
                update.AltLong = altLng.ToString(CultureInfo.InvariantCulture);
            }

            if (update.UpdateBirthCoordinates || update.UpdateAltCoordinates) updates.Add(update);
        }

        var timer = new Stopwatch();
        timer.Start();
        
        if (updates.Count > 0)
            _persistedCacheRepository.BulkUpdatePersons(updates, importId, userId);

        timer.Stop();

        _ilog.WriteLine("Time taken: " + timer.Elapsed.ToString(@"m\:ss\.fff"),2);
     
        _ilog.WriteLine("found " + updates.Count + " locations", 2);

        _persistedImportCacheRepository.SetCCProcessed(importId, userId);
    }

    private static bool TryCoordinates(PlaceLookup? match, out decimal lat, out decimal lng)
    {
        lat = lng = 0;
        const NumberStyles style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint
            | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite;
        return match != null
            && decimal.TryParse(match.Lat, style, CultureInfo.InvariantCulture, out lat) && lat is >= -90 and <= 90
            && decimal.TryParse(match.Lng, style, CultureInfo.InvariantCulture, out lng) && lng is >= -180 and <= 180;
    }

    public async Task<CommandResult> Handle(UpdatePersonLocationsCommand request, CancellationToken cancellationToken)
    {
        var userId = _auth.GetUser();
        if (userId < 0)
        {
            return CommandResult.Fail(CommandResultType.Unauthorized);
        }

        var importId = _persistedImportCacheRepository.GetCurrentImportId(userId);
        if (importId < 0)
            return CommandResult.Fail(CommandResultType.InvalidRequest, "Select one of your imports before applying coordinates.");
         
        _ilog.WriteLine("UpdatePersonLocations started",2);

        

        await Task.Run(() => Execute(importId, userId), cancellationToken);

        

        return CommandResult.Success();
    }
}

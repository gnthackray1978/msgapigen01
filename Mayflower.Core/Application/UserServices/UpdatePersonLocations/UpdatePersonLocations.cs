using System.Collections.Generic;
using System.Diagnostics;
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

        var placeCache = new PlaceLookupCache(_placeRepository, new PlaceNameFormatter());

        placeCache.Load();

        _ilog.WriteLine("UpdatePersonLocations: " + locations.Count + " locations", 2);

        int count = 0;

        List<PlaceLocationDto> locationstp = new List<PlaceLocationDto>();

        foreach (var location in locations)
        {
            var match = placeCache.Search(location.Location);

            if (match != null)
            {
                location.Lat = match.Lat;
                location.Lng = match.Lng;
            }

            match = placeCache.Search(location.AltLocation);

            if (match != null)
            {
                location.AltLat = match.Lat;
                location.AltLng = match.Lng;
            }

            if (location.Lat != "" || location.AltLat != "")
            {
                count++;
              //  _persistedCacheRepository.UpdatePersons(location.Id, location.Lat, location.Lng, location.AltLat,
              //      location.AltLng);

              var idx = locationstp.FindIndex(f => f.Id == location.Id);

              if (idx == -1)
              {
                  locationstp.Add(new PlaceLocationDto()
                  {
                      Id = location.Id,
                      BirthLat = location.Lat,
                      AltLat = location.AltLat,
                      AltLong = location.AltLng,
                      BirthLong = location.Lng
                  });
              }
            }
        }

        var timer = new Stopwatch();
        timer.Start();
        
        _persistedCacheRepository.BulkUpdatePersons(locationstp, importId, userId);

        timer.Stop();

        _ilog.WriteLine("Time taken: " + timer.Elapsed.ToString(@"m\:ss\.fff"),2);
     
        _ilog.WriteLine("found " + count + "locations", 2);

        _persistedImportCacheRepository.SetCCProcessed(importId, userId);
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

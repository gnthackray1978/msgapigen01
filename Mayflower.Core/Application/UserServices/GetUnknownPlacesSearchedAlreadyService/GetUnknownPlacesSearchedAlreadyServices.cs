using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FTMContextNet.Application.Mapping;
using LoggingLib;
using MediatR;
using Mayflower.Core.Application.Models.Read;
using Mayflower.Core.Data.Repositories.Places;
using Mayflower.Core.Domain.Entities.NonPersistent.Places;

namespace Mayflower.Core.Application.UserServices.GetUnknownPlacesSearchedAlreadyService
{
    public class GetUnknownPlacesSearchedAlreadyServices :
        IRequestHandler<GetUnknownPlacesSearchedAlreadyQuery, IEnumerable<PlaceModel>>
    {
        private readonly Ilog _iLog;
        private readonly IPlaceRepository _placeRepository;
        private readonly IReadModelMapper _iMapper;

        public GetUnknownPlacesSearchedAlreadyServices(IPlaceRepository placeRepository, Ilog iLog, IReadModelMapper iMapper)
        {
            _iLog = iLog;
            _placeRepository = placeRepository;
            _iMapper = iMapper;
        }
         
        public async Task<IEnumerable<PlaceModel>> Handle(GetUnknownPlacesSearchedAlreadyQuery request, 
            CancellationToken cancellationToken)
        {
            _iLog.WriteCounter("Executing GetUnknownPlacesSearchedAlreadyServices");


            IEnumerable<PlaceLookup> tp = new List<PlaceLookup>();

            await Task.Run(() =>
            {
                tp = _placeRepository.GetUnknownPlacesIgnoreSearchedAlready()
                    .Take(request.Amount);
            }, cancellationToken);


            return _iMapper.Map(tp);
        }
    }
}
